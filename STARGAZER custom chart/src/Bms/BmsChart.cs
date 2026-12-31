using System;
using System.Collections.Generic;
using System.IO;

namespace STARGAZER_custom_chart
{
    // BMS 텍스트 파서. 게임/Harmony/Unity 객체는 건드리지 않는다.
    // 범위: 기본/변속 BPM(#BPM 헤더, 채널 03/08, #BPM<id>), 마디 길이 변경(채널 02, 기본 4/4), 정지(채널 09, #STOP<id>),
    // 롱노트(#WAV 키워드, #LNOBJ, 채널 51~59 / 61~69), 7K/9K/2P 채널 정규화.
    internal enum BmsNoteKind
    {
        Normal,
        HoldStart,
        HoldEnd,
    }

    internal sealed class BmsNoteEvent
    {
        public BmsNoteEvent(int channel, int beatNumerator, int beatDenominator, string soundId, BmsNoteKind kind, int originalChannel = 0)
        {
            Channel = channel;
            OriginalChannel = originalChannel != 0 ? originalChannel : channel;
            BeatNumerator = beatNumerator;
            BeatDenominator = beatDenominator;
            SoundId = soundId;
            Kind = kind;
        }

        public int Channel { get; internal set; }
        public int OriginalChannel { get; }
        public int BeatNumerator { get; }
        public int BeatDenominator { get; }
        public string SoundId { get; }
        public BmsNoteKind Kind { get; internal set; }
    }

    internal sealed class BmsMeasure
    {
        public BmsMeasure(int index, double lengthRatio = 1.0, double bpm = 120.0)
        {
            Index = index;
            LengthRatio = lengthRatio;
            Bpm = bpm;
        }

        public int Index { get; }
        public double LengthRatio { get; internal set; }
        public double Bpm { get; internal set; }
        public List<BmsNoteEvent> Notes { get; } = new List<BmsNoteEvent>();
    }

    internal sealed partial class BmsChart
    {
        // 기본 마디 길이(4/4 = 4비트). 채널 02(#mmm02)가 있는 마디는 LengthRatio 배율로 스케일한다.
        private const int MeasureBeats = 4;
        // 극대 마디 배율/정지 길이 상한(4/4 마디 1000개).
        private const double MaxMeasureLengthRatio = 1000.0;

        // BMS 채널을 게임의 4개 레인(16=위, 12=아래, 13=왼쪽, 11=오른쪽; HookNoteProbes.BmsInject 참고)에 매핑하기 위한 정규화.
        // 1P 7키/9키 및 2P 채널(21~29)을 1P 기본 4레인 채널(11, 12, 13, 16)로 순환 정규화한다.
        internal static int NormalizeToCoreChannel(int channel)
        {
            return channel switch
            {
                // 1P 기본 레인 채널 (16=위, 12=아래, 13=왼쪽, 11=오른쪽)
                11 or 12 or 13 or 16 => channel,
                // 1P 7K/9K 확장 건반 및 턴테이블
                14 => 16,
                15 => 12,
                18 => 11,
                19 => 13,
                // 2P 1P 대응 (21~29)
                26 => 16,
                22 => 12,
                23 => 13,
                21 => 11,
                24 => 16,
                25 => 12,
                28 => 11,
                29 => 13,
                _ => channel
            };
        }

        private const int MaxCachedCharts = 64;
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, (DateTime LastWriteUtc, long FileLength, BmsChart Chart, long AccessSeq)> ChartCache =
            new Dictionary<string, (DateTime, long, BmsChart, long)>(StringComparer.OrdinalIgnoreCase);
        private static long _chartCacheAccessSeq;

        public static void ClearCache()
        {
            lock (CacheLock)
            {
                ChartCache.Clear();
            }
        }

        public double Bpm { get; private set; } = 120;
        public List<BmsMeasure> Measures { get; } = new List<BmsMeasure>();
        public List<string> Warnings { get; } = new List<string>();

        // 사운드 ID -> 노트 종류. 로그로 매핑 결과를 확인할 수 있게 공개해 둔다.
        public IReadOnlyDictionary<string, BmsNoteKind> SoundKinds { get; private set; }
            = new Dictionary<string, BmsNoteKind>();

        public static BmsChart? TryGetOrParse(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return null;
            }

            if (!TryReadFileStamp(filePath, out string fullPath, out bool exists, out DateTime lastWriteUtc, out long fileLength))
            {
                return null;
            }

            if (!exists || fileLength > SafeTextReader.MaxTextFileBytes)
            {
                RemoveCachedChart(fullPath);
                return null;
            }

            BmsChart? cached = TryTakeCachedChart(fullPath, lastWriteUtc, fileLength);
            if (cached is not null)
            {
                return cached;
            }

            BmsChart? parsed = TryParseInternal(fullPath, sizeAlreadyChecked: true);
            StoreCachedChart(fullPath, lastWriteUtc, fileLength, parsed);
            return parsed;
        }

        private static bool TryReadFileStamp(
            string filePath,
            out string fullPath,
            out bool exists,
            out DateTime lastWriteUtc,
            out long fileLength)
        {
            fullPath = string.Empty;
            exists = false;
            lastWriteUtc = default;
            fileLength = 0L;

            try
            {
                fullPath = Path.GetFullPath(filePath);
                var info = new FileInfo(fullPath);
                exists = info.Exists;
                lastWriteUtc = exists ? info.LastWriteTimeUtc : default;
                fileLength = exists ? info.Length : 0L;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RemoveCachedChart(string fullPath)
        {
            lock (CacheLock)
            {
                ChartCache.Remove(fullPath);
            }
        }

        private static BmsChart? TryTakeCachedChart(string fullPath, DateTime lastWriteUtc, long fileLength)
        {
            lock (CacheLock)
            {
                if (ChartCache.TryGetValue(fullPath, out var cached)
                    && cached.LastWriteUtc == lastWriteUtc
                    && cached.FileLength == fileLength)
                {
                    ChartCache[fullPath] = (cached.LastWriteUtc, cached.FileLength, cached.Chart, ++_chartCacheAccessSeq);
                    return cached.Chart;
                }
            }

            return null;
        }

        private static void StoreCachedChart(string fullPath, DateTime lastWriteUtc, long fileLength, BmsChart? parsed)
        {
            lock (CacheLock)
            {
                if (parsed is null)
                {
                    ChartCache.Remove(fullPath);
                    return;
                }

                if (!ChartCache.ContainsKey(fullPath) && ChartCache.Count >= MaxCachedCharts)
                {
                    EvictOldestCachedChart();
                }

                ChartCache[fullPath] = (lastWriteUtc, fileLength, parsed, ++_chartCacheAccessSeq);
            }
        }

        private static void EvictOldestCachedChart()
        {
            string? oldestKey = null;
            long oldestSeq = long.MaxValue;
            foreach (var kvp in ChartCache)
            {
                if (kvp.Value.AccessSeq < oldestSeq)
                {
                    oldestSeq = kvp.Value.AccessSeq;
                    oldestKey = kvp.Key;
                }
            }

            if (oldestKey is not null)
            {
                ChartCache.Remove(oldestKey);
            }
        }

        public static BmsChart? TryParse(string filePath) => TryParseInternal(filePath, sizeAlreadyChecked: false);
    }
}
