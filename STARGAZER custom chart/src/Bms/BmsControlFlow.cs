#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace STARGAZER_custom_chart
{
    /// <summary>
    /// BMS 제어 구문을 풀어 고른 갈래의 줄만 남깁니다. 리듬게임 모드 여덟 곳이 namespace만 다른 같은 파일을 씁니다(한 곳만 고치지 말 것).
    /// 받는 것: <c>#RANDOM</c>·<c>#SETRANDOM</c>·<c>#IF</c>·<c>#ELSEIF</c>·<c>#ELSE</c>·<c>#ENDIF</c>(<c>#IFEND</c>·<c>#END IF</c>)·<c>#ENDRANDOM</c>,
    /// <c>#SWITCH</c>·<c>#SETSWITCH</c>·<c>#CASE</c>·<c>#SKIP</c>·<c>#DEF</c>·<c>#ENDSW</c>.
    ///
    /// 풀지 않으면 모든 갈래의 마디 줄이 한꺼번에 들어가 노트가 겹치고 롱노트 짝이 엉킵니다. 무작위 대신 늘 같은 갈래를 고릅니다
    /// (<c>#SETRANDOM n</c>·<c>#SETSWITCH n</c>이면 n, 아니면 1). 커스텀 곡은 플레이마다 같은 차트가 나와야 기록과 연습에 의미가 있기 때문입니다.
    /// SWITCH는 C처럼 맞는 CASE부터 SKIP까지 읽고, 맞는 것이 없으면 DEF부터 읽습니다. 바깥 갈래가 버려졌으면 안쪽도 모두 버립니다.
    /// 버린 줄은 빈 문자열로 바꿔 줄 위치를 지키고, 제어 구문이 없으면 받은 것을 그대로 돌려줍니다(할당 없음).
    /// </summary>
    internal static class BmsControlFlow
    {
        /// <summary>늘 고르는 갈래 번호(<c>#SETRANDOM</c>·<c>#SETSWITCH</c>가 없을 때).</summary>
        internal const int DefaultBranch = 1;

        internal sealed class Report
        {
            /// <summary>읽은 갈래 안에서 만난 <c>#RANDOM</c>/<c>#SETRANDOM</c> 수.</summary>
            public int RandomBlocks;
            /// <summary>읽은 갈래 안에서 만난 <c>#SWITCH</c>/<c>#SETSWITCH</c> 수.</summary>
            public int SwitchBlocks;
            /// <summary>그 가운데 고를 번호를 차트가 정해 주지 않은 것(<c>#RANDOM</c>·<c>#SWITCH</c>). 다른 플레이어에서는 다른 갈래가 나올 수 있습니다.</summary>
            public int UnpinnedBlocks;
            /// <summary>파일 끝까지 닫히지 않은 <c>#IF</c>·<c>#SWITCH</c> 수(<see cref="Mismatches"/>에도 들어갑니다).</summary>
            public int UnclosedBlocks;
            /// <summary>갈래가 버려져 지운 명령 줄 수(빈 줄·주석 제외).</summary>
            public int SkippedLines;
            /// <summary>짝이 맞지 않는 <c>#IF</c>/<c>#ENDIF</c> 등(파일 끝까지 열린 블록 포함).</summary>
            public int Mismatches;

            public bool HasControlFlow => RandomBlocks > 0 || SwitchBlocks > 0 || SkippedLines > 0 || Mismatches > 0;

            /// <summary>로그에 남길 한 줄 설명. 제어 구문이 없으면 null입니다.</summary>
            public string Describe()
            {
                if (!HasControlFlow)
                    return null;
                string text = "#RANDOM/#IF 갈래가 있어 " + DefaultBranch.ToString(CultureInfo.InvariantCulture) +
                    "번(#SETRANDOM이면 그 값) 갈래만 읽습니다(다른 갈래의 줄 " + SkippedLines.ToString(CultureInfo.InvariantCulture) + "개 제외)";
                return Mismatches > 0
                    ? text + ". #IF/#ENDIF 짝이 " + Mismatches.ToString(CultureInfo.InvariantCulture) + "곳 맞지 않습니다"
                    : text;
            }
        }

        private enum Command { None, Random, SetRandom, EndRandom, If, ElseIf, Else, EndIf, Switch, SetSwitch, Case, Skip, Def, EndSwitch }

        /// <summary>열린 <c>#IF</c> 또는 <c>#SWITCH</c>. <see cref="IsActive"/>는 바깥 블록까지 반영한 값입니다.</summary>
        private sealed class Frame
        {
            public bool IsSwitch;
            public bool ParentActive;
            /// <summary>이미 어떤 갈래(IF·CASE·DEF)로 들어갔는지.</summary>
            public bool Taken;
            /// <summary>지금 이 갈래를 읽는 중인지.</summary>
            public bool Reading;
            /// <summary><c>#SKIP</c>을 만나 <c>#ENDSW</c>까지 버리는 중인지.</summary>
            public bool Skipped;
            /// <summary>SWITCH가 고른 값.</summary>
            public int Value;
            /// <summary>열릴 때의 RANDOM 깊이. 안쪽 RANDOM이 <c>#ENDRANDOM</c> 없이 끝나도 바깥 값으로 돌아오게 합니다.</summary>
            public int RandomDepth;
            public bool IsActive => ParentActive && Reading && !Skipped;
        }

        private struct RandomValue
        {
            public int Value;
            /// <summary>RANDOM이 열릴 때의 블록 깊이. <c>#ENDRANDOM</c>에서 <c>#ENDIF</c>를 빠뜨린 IF를 함께 닫습니다.</summary>
            public int FrameDepth;
        }

        private static readonly string[] LineSeparators = { "\r\n", "\n", "\r" };

        /// <summary>파일 내용 전체를 받는 꼴. 제어 구문이 없으면 받은 문자열을 그대로 돌려줍니다.</summary>
        internal static string Apply(string content, out Report report)
        {
            if (string.IsNullOrEmpty(content) || !ContainsControlFlow(content))
            {
                report = new Report();
                return content;
            }
            return string.Join("\n", Apply(content.Split(LineSeparators, StringSplitOptions.None), out report));
        }

        /// <summary>줄 배열을 받는 꼴. 제어 구문이 없으면 받은 배열을 그대로 돌려줍니다.</summary>
        internal static string[] Apply(string[] lines, out Report report)
        {
            report = new Report();
            if (lines == null || !ContainsControlFlow(lines))
                return lines;

            var result = new string[lines.Length];
            var state = new BranchState(report);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                bool active = state.IsActive;
                int start = line == null ? -1 : CommandStart(line, 0, line.Length);
                int argumentAt = 0;
                Command command = start < 0 ? Command.None : ReadCommand(line, start, line.Length, out argumentAt);
                if (command == Command.None)
                {
                    result[i] = active ? line : string.Empty;
                    if (!active && start >= 0)
                        report.SkippedLines++;
                    continue;
                }

                result[i] = string.Empty;
                state.Step(command, ReadPositive(line, argumentAt));
            }

            state.Finish();
            return result;
        }

        /// <summary>제어 명령을 차례로 받아 지금 줄을 읽을지 정합니다. 열린 <c>#RANDOM</c> 값과 <c>#IF</c>·<c>#SWITCH</c> 블록을 쌓아 둡니다.</summary>
        private sealed class BranchState
        {
            private readonly Stack<RandomValue> _randoms = new Stack<RandomValue>();
            private readonly Stack<Frame> _frames = new Stack<Frame>();
            private readonly Report _report;

            public BranchState(Report report)
            {
                _report = report;
            }

            public bool IsActive => _frames.Count == 0 || _frames.Peek().IsActive;

            public void Step(Command command, int argument)
            {
                switch (command)
                {
                    case Command.Random: OpenRandom(DefaultBranch, isPinned: false); break;
                    case Command.SetRandom: OpenRandom(argument, isPinned: true); break;
                    case Command.EndRandom: CloseRandom(); break;
                    case Command.If: OpenIf(argument); break;
                    case Command.ElseIf: NextIfBranch(isElse: false, argument); break;
                    case Command.Else: NextIfBranch(isElse: true, argument); break;
                    case Command.EndIf: CloseIf(); break;
                    case Command.Switch: OpenSwitch(DefaultBranch, isPinned: false); break;
                    case Command.SetSwitch: OpenSwitch(argument, isPinned: true); break;
                    case Command.Case: EnterCase(isDefault: false, argument); break;
                    case Command.Def: EnterCase(isDefault: true, argument); break;
                    case Command.Skip: SkipToEnd(); break;
                    case Command.EndSwitch: CloseSwitch(); break;
                }
            }

            /// <summary>파일 끝까지 닫히지 않은 블록을 셉니다.</summary>
            public void Finish()
            {
                _report.UnclosedBlocks = _frames.Count;
                _report.Mismatches += _frames.Count;
            }

            private void OpenRandom(int value, bool isPinned)
            {
                // 버려진 갈래 안의 RANDOM도 짝(ENDRANDOM)이 바깥 값을 꺼내지 않게 똑같이 쌓습니다.
                if (IsActive)
                {
                    _report.RandomBlocks++;
                    CountUnpinned(isPinned);
                }
                _randoms.Push(new RandomValue { Value = BranchOrDefault(value), FrameDepth = _frames.Count });
            }

            private void CloseRandom()
            {
                if (_randoms.Count == 0)
                {
                    _report.Mismatches++;
                    return;
                }
                int depth = _randoms.Pop().FrameDepth;
                while (_frames.Count > depth)
                {
                    _frames.Pop();
                    _report.Mismatches++;
                }
            }

            private void OpenIf(int argument)
            {
                // RANDOM 없는 IF는 잘못된 파일이지만 내용을 살립니다(버리면 노트가 통째로 사라짐).
                bool matches = _randoms.Count == 0 || argument == _randoms.Peek().Value;
                if (_randoms.Count == 0)
                    _report.Mismatches++;
                _frames.Push(new Frame { ParentActive = IsActive, Taken = matches, Reading = matches, RandomDepth = _randoms.Count });
            }

            private void NextIfBranch(bool isElse, int argument)
            {
                if (!TryPeek(isSwitch: false, out Frame top))
                    return;
                DropRandomsAbove(top.RandomDepth);
                top.Reading = !top.Taken && (isElse || (_randoms.Count > 0 && argument == _randoms.Peek().Value));
                top.Taken |= top.Reading || isElse;
            }

            private void CloseIf()
            {
                if (!TryPeek(isSwitch: false, out Frame top))
                    return;
                DropRandomsAbove(top.RandomDepth);
                _frames.Pop();
            }

            private void OpenSwitch(int value, bool isPinned)
            {
                bool active = IsActive;
                if (active)
                {
                    _report.SwitchBlocks++;
                    CountUnpinned(isPinned);
                }
                _frames.Push(new Frame
                {
                    IsSwitch = true,
                    ParentActive = active,
                    Value = BranchOrDefault(value),
                    RandomDepth = _randoms.Count,
                });
            }

            private void EnterCase(bool isDefault, int argument)
            {
                // 이미 읽는 중이면 다음 CASE를 지나 계속 읽습니다. DEF는 앞에서 맞는 CASE가 없었을 때만 여기서 시작합니다.
                if (TryPeek(isSwitch: true, out Frame top) && !top.Taken && (isDefault || argument == top.Value))
                    top.Taken = top.Reading = true;
            }

            private void SkipToEnd()
            {
                if (TryPeek(isSwitch: true, out Frame top) && top.Reading)
                    top.Skipped = true;
            }

            private void CloseSwitch()
            {
                if (!HasOpenSwitch())
                {
                    _report.Mismatches++;
                    return;
                }
                // ENDIF를 빠뜨린 IF는 이 SWITCH에 속한 것으로 보고 함께 닫습니다.
                Frame closed;
                while (!(closed = _frames.Pop()).IsSwitch)
                    _report.Mismatches++;
                DropRandomsAbove(closed.RandomDepth);
            }

            /// <summary>가장 안쪽 블록이 찾는 종류일 때만 꺼내 봅니다. 아니면 짝이 맞지 않는 것으로 셉니다.</summary>
            private bool TryPeek(bool isSwitch, out Frame top)
            {
                top = _frames.Count > 0 ? _frames.Peek() : null;
                if (top != null && top.IsSwitch == isSwitch)
                    return true;
                _report.Mismatches++;
                return false;
            }

            private void DropRandomsAbove(int depth)
            {
                while (_randoms.Count > depth)
                    _randoms.Pop();
            }

            private bool HasOpenSwitch()
            {
                foreach (Frame frame in _frames)
                {
                    if (frame.IsSwitch)
                        return true;
                }
                return false;
            }

            private void CountUnpinned(bool isPinned)
            {
                if (!isPinned)
                    _report.UnpinnedBlocks++;
            }

            private static int BranchOrDefault(int value) => value > 0 ? value : DefaultBranch;
        }

        private static bool ContainsControlFlow(string[] lines)
        {
            foreach (string line in lines)
            {
                if (line == null)
                    continue;
                int start = CommandStart(line, 0, line.Length);
                if (start >= 0 && ReadCommand(line, start, line.Length, out _) != Command.None)
                    return true;
            }
            return false;
        }

        private static bool ContainsControlFlow(string content)
        {
            int at = 0;
            while (at < content.Length)
            {
                int end = content.IndexOfAny(NewLines, at);
                if (end < 0)
                    end = content.Length;
                int start = CommandStart(content, at, end);
                if (start >= 0 && ReadCommand(content, start, end, out _) != Command.None)
                    return true;
                at = end + 1;
            }
            return false;
        }

        private static readonly char[] NewLines = { '\r', '\n' };

        /// <summary>줄 앞의 빈칸(과 BOM)을 지나 <c>#</c>의 자리. 명령 줄이 아니면 -1.</summary>
        private static int CommandStart(string text, int from, int end)
        {
            while (from < end && (char.IsWhiteSpace(text[from]) || text[from] == '\uFEFF'))
                from++;
            return from < end && text[from] == '#' ? from : -1;
        }

        private static Command ReadCommand(string text, int start, int end, out int argumentAt)
        {
            int nameAt = start + 1;
            argumentAt = nameAt;
            if (nameAt >= end)
                return Command.None;
            // 마디 줄(#00116:…)과 대부분의 헤더는 첫 글자로 바로 거릅니다.
            switch (text[nameAt])
            {
                case 'R': case 'r': case 'S': case 's': case 'I': case 'i':
                case 'E': case 'e': case 'C': case 'c': case 'D': case 'd':
                    break;
                default:
                    return Command.None;
            }

            int nameEnd = nameAt;
            while (nameEnd < end && !char.IsWhiteSpace(text[nameEnd]))
                nameEnd++;
            argumentAt = nameEnd;
            while (argumentAt < end && char.IsWhiteSpace(text[argumentAt]))
                argumentAt++;
            bool hasArgument = argumentAt < end;

            foreach (KeyValuePair<string, Command> pair in Commands)
            {
                if (pair.Key.Length != nameEnd - nameAt ||
                    string.Compare(text, nameAt, pair.Key, 0, pair.Key.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                // 값이 있어야 하는 명령에 값이 없으면 명령으로 보지 않습니다.
                return hasArgument || !NeedsArgument(pair.Value) ? pair.Value : Command.None;
            }
            return Command.None;
        }

        private static readonly KeyValuePair<string, Command>[] Commands =
        {
            new KeyValuePair<string, Command>("RANDOM", Command.Random),
            new KeyValuePair<string, Command>("SETRANDOM", Command.SetRandom),
            new KeyValuePair<string, Command>("ENDRANDOM", Command.EndRandom),
            new KeyValuePair<string, Command>("IF", Command.If),
            new KeyValuePair<string, Command>("ELSEIF", Command.ElseIf),
            new KeyValuePair<string, Command>("ELSE", Command.Else),
            new KeyValuePair<string, Command>("ENDIF", Command.EndIf),
            new KeyValuePair<string, Command>("IFEND", Command.EndIf),
            new KeyValuePair<string, Command>("END", Command.EndIf),
            new KeyValuePair<string, Command>("SWITCH", Command.Switch),
            new KeyValuePair<string, Command>("SETSWITCH", Command.SetSwitch),
            new KeyValuePair<string, Command>("CASE", Command.Case),
            new KeyValuePair<string, Command>("SKIP", Command.Skip),
            new KeyValuePair<string, Command>("DEF", Command.Def),
            new KeyValuePair<string, Command>("ENDSW", Command.EndSwitch),
            new KeyValuePair<string, Command>("ENDSWITCH", Command.EndSwitch),
        };

        private static bool NeedsArgument(Command command)
        {
            return command == Command.Random || command == Command.SetRandom || command == Command.If || command == Command.ElseIf ||
                command == Command.Switch || command == Command.SetSwitch || command == Command.Case;
        }

        /// <summary>값의 첫 낱말을 0보다 큰 정수로 읽습니다. 아니면 -1(어느 갈래와도 맞지 않음).</summary>
        private static int ReadPositive(string line, int at)
        {
            int end = at;
            while (end < line.Length && !char.IsWhiteSpace(line[end]))
                end++;
            return end > at && int.TryParse(line.Substring(at, end - at), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value > 0
                ? value
                : -1;
        }
    }
}
