#!/usr/bin/env python3
"""저장소 텍스트 파일 위생 검사: UTF-8 디코딩 실패와 눈에 안 보이는 제어 문자를 잡는다.

왜: 셸 heredoc으로 문서를 고치다가 "\\a"가 BEL(0x07) 문자로 들어간 일이 있었다(v1.2.26에서 수정).
GitHub와 편집기에서는 거의 보이지 않아 리뷰로 잡기 어렵다. 탭·CR·LF 외의 C0 제어 문자와 DEL(0x7F)은
소스·문서에 들어갈 이유가 없으므로 CI와 release.ps1에서 막는다.

사용: python3 scripts/check_text_hygiene.py   (저장소 루트에서, git이 추적하는 파일만 검사)
종료 코드: 0 = 문제 없음, 1 = 문제 발견, 2 = git 실행 실패.
"""
import subprocess
import sys

EXTENSIONS = (".cs", ".md", ".ps1", ".py", ".yml", ".yaml", ".csproj", ".slnx", ".xml", ".props", ".targets", ".bat", ".txt", ".json")
ALLOWED_CONTROLS = {"\t", "\r", "\n"}


def tracked_files():
    try:
        out = subprocess.run(["git", "ls-files", "-z"], check=True, capture_output=True).stdout
    except (OSError, subprocess.CalledProcessError) as ex:
        print(f"[hygiene] git ls-files 실패: {ex}", file=sys.stderr)
        sys.exit(2)
    return [p for p in out.decode("utf-8").split("\0") if p.lower().endswith(EXTENSIONS)]


def check(path):
    problems = []
    try:
        with open(path, "rb") as handle:
            data = handle.read()
    except OSError as ex:
        return [f"{path}: 읽기 실패: {ex}"]

    try:
        text = data.decode("utf-8-sig")
    except UnicodeDecodeError as ex:
        return [f"{path}: UTF-8이 아닙니다 (바이트 {ex.start})"]

    for line_no, line in enumerate(text.split("\n"), start=1):
        for col, ch in enumerate(line, start=1):
            if (ord(ch) < 0x20 and ch not in ALLOWED_CONTROLS) or ord(ch) == 0x7F:
                problems.append(f"{path}:{line_no}:{col}: 제어 문자 U+{ord(ch):04X}")
    return problems


def main():
    files = tracked_files()
    problems = [p for path in files for p in check(path)]
    if problems:
        print("[hygiene] 문제 발견:")
        for problem in problems:
            print("  " + problem)
        return 1

    print(f"[hygiene] 통과: 텍스트 파일 {len(files)}개에 UTF-8 오류·제어 문자 없음")
    return 0


if __name__ == "__main__":
    sys.exit(main())
