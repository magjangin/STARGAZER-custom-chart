using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace STARGAZER_custom_chart
{
    internal static partial class SafeTextReader
    {
        /// <summary>
        /// info.txt / config.txt / .bms 같은 텍스트 설정·차트 파일의 상한. 폴더에 엉뚱한 대용량 .txt가 섞여 있어도
        /// 통째로 메모리에 올려 시작이 느려지거나 메모리를 쓰지 않도록 이 크기를 넘으면 읽지 않는다.
        /// (실제 BMS 차트는 수백 KB 수준이라 16MB면 충분히 넉넉하다.)
        /// </summary>
        public const long MaxTextFileBytes = 16L * 1024 * 1024;

        /// <summary>다른 프로세스가 쓰기로 열어 둔 파일도 읽을 수 있게 공유 모드로 UTF-8(BOM 자동 감지) 텍스트를 읽는다.</summary>
        internal static string ReadAllTextShared(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxTextFileBytes)
            {
                throw new InvalidDataException($"텍스트 파일이 상한({MaxTextFileBytes}바이트)을 초과했습니다: {path}");
            }
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        /// <summary>UTF-8(BOM 없음)로 임시 파일에 먼저 쓴 뒤 원자적으로 교체한다.</summary>
        internal static void WriteAllTextAtomic(string path, string contents)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(tmpPath, contents, Utf8NoBom);
                File.Move(tmpPath, path, overwrite: true);
            }
            catch
            {
                try
                {
                    if (File.Exists(tmpPath))
                    {
                        File.Delete(tmpPath);
                    }
                }
                catch
                {
                }

                throw;
            }
        }

        /// <summary>파일이 <see cref="MaxTextFileBytes"/>를 넘으면 true. 파일이 없거나 길이를 못 읽으면 false.</summary>
        public static bool IsTooLarge(string filePath)
        {
            try
            {
                var info = new FileInfo(filePath);
                return info.Exists && info.Length > MaxTextFileBytes;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 파일의 바이트와 BOM을 분석하여 최적의 인코딩으로 전체 라인을 읽어옵니다.
        /// 첫 줄의 UTF-8 BOM(\uFEFF)은 자동으로 제거되어 #WAV, #BPM, 제목 등의 헤더 파싱이 누락되지 않습니다.
        /// </summary>
        public static string[] ReadAllLines(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return Array.Empty<string>();
            }

            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                if (length == 0 || length > MaxTextFileBytes)
                {
                    return Array.Empty<string>();
                }

                byte[] bytes = new byte[(int)length];
                int totalRead = ReadStreamChunk(stream, bytes, 0, bytes.Length);

                if (totalRead == 0)
                {
                    return Array.Empty<string>();
                }

                string content = DecodeBytes(bytes, totalRead);

                var lines = new List<string>();
                using (var reader = new StringReader(content))
                {
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        lines.Add(line);
                    }
                }

                return lines.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        internal static int ReadStreamChunk(FileStream stream, byte[] buffer, int offset, int maxCount)
        {
            int total = 0;
            while (total < maxCount)
            {
                int chunk = stream.Read(buffer, offset + total, maxCount - total);
                if (chunk <= 0)
                {
                    break;
                }
                total += chunk;
            }

            return total;
        }

        /// <summary>
        /// 텍스트 파일을 한 줄씩 지연 스트리밍으로 열거합니다. 헤더만 읽고 중간에 break할 때
        /// 파일 전체를 메모리에 올리지 않고 앞부분 청크만 읽어 대용량 BMS 메타데이터 조회 비용을 최소화합니다.
        /// </summary>
        public static IEnumerable<string> EnumerateLines(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                yield break;
            }

            FileStream? stream = null;
            StreamReader? reader = null;
            try
            {
                stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                if (length == 0 || length > MaxTextFileBytes)
                {
                    stream.Dispose();
                    stream = null;
                }
                else
                {
                    Encoding encoding = DetectStreamEncoding(stream, out int bomLength);
                    stream.Seek(bomLength, SeekOrigin.Begin);
                    reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: false);
                    stream = null; // reader가 소유권 인계
                }
            }
            catch
            {
                reader?.Dispose();
                stream?.Dispose();
                reader = null;
            }

            if (reader is null)
            {
                yield break;
            }

            using (reader)
            {
                bool firstLine = true;
                while (TryReadNextLine(reader, out string? line) && line is not null)
                {
                    if (firstLine)
                    {
                        firstLine = false;
                        line = line.TrimStart('\uFEFF');
                    }

                    yield return TextNormalizer.Compose(line);
                }
            }
        }

        private static bool TryReadNextLine(StreamReader reader, out string? line)
        {
            try
            {
                line = reader.ReadLine();
                return line is not null;
            }
            catch
            {
                line = null;
                return false;
            }
        }
    }
}
