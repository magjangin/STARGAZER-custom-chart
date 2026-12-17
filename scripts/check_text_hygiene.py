#!/usr/bin/env python3
"""저장소 텍스트 파일 위생 검사: UTF-8 디코딩 실패와 눈에 안 보이는 제어 문자를 잡는다.

왜: 셸 heredoc으로 문서를 고치다가 "\\a"가 BEL(0x07) 문자로 들어간 일이 있었다(v1.2.26에서 수정).
GitHub와 편집기에서는 거의 보이지 않아 리뷰로 잡기 어렵다. 탭·CR·LF 외의 C0 제어 문자와 DEL(0x7F)은
소스·문서에 들어갈 이유가 없으므로 CI와 release.ps1에서 막는다. 같은 이유로 C1 제어 문자(인코딩 오인 흔적),
BiDi 서식 문자(Trojan Source), 파일 중간 BOM도 잡는다(v1.4.1).

사용: python3 scripts/check_text_hygiene.py   (저장소 루트에서, git이 추적하는 파일만 검사)
종료 코드: 0 = 문제 없음, 1 = 문제 발견, 2 = git 실행 실패.
"""
import subprocess
import sys

EXTENSIONS = (".cs", ".md", ".ps1", ".py", ".yml", ".yaml", ".csproj", ".slnx", ".xml", ".props", ".targets", ".bat", ".txt", ".json")
# 확장자가 없는 저장소 설정 파일도 텍스트라 같은 검사를 받는다.
DOTFILES = (".gitignore", ".gitattributes", ".editorconfig")
ALLOWED_CONTROLS = {"\t", "\r", "\n"}

# 화면에 보이지 않지만 의미를 바꾸는 문자(코드 리뷰로 잡기 어려움):
#  - C1 제어 문자(U+0080~U+009F): CP949/Shift-JIS 바이트를 Latin-1로 잘못 디코딩·재저장할 때 흔히 생긴다.
#  - 양방향(BiDi) 서식 문자: 소스 표시 순서를 뒤집는 "Trojan Source"(CVE-2021-42574) 수법에 쓰인다.
#  - 파일 중간의 U+FEFF: 파일을 이어 붙이거나 BOM 붙은 조각을 붙여 넣을 때 들어가, C#·BMS 헤더 비교를 조용히 깨뜨린다.
#    (파일 맨 앞 BOM은 utf-8-sig 디코딩이 이미 떼므로 여기 걸리지 않는다.)
INVISIBLE_NAMES = {
    0x061C: "ARABIC LETTER MARK",
    0x200E: "LEFT-TO-RIGHT MARK",
    0x200F: "RIGHT-TO-LEFT MARK",
    0x202A: "LEFT-TO-RIGHT EMBEDDING",
    0x202B: "RIGHT-TO-LEFT EMBEDDING",
    0x202C: "POP DIRECTIONAL FORMATTING",
    0x202D: "LEFT-TO-RIGHT OVERRIDE",
    0x202E: "RIGHT-TO-LEFT OVERRIDE",
    0x2066: "LEFT-TO-RIGHT ISOLATE",
    0x2067: "RIGHT-TO-LEFT ISOLATE",
    0x2068: "FIRST STRONG ISOLATE",
    0x2069: "POP DIRECTIONAL ISOLATE",
    0xFEFF: "BOM(파일 중간)",
}


MID_FILE_BOM = chr(0xFEFF)


def is_text_target(path):
    lower = path.lower()
    return lower.endswith(EXTENSIONS) or lower.rsplit("/", 1)[-1] in DOTFILES


def tracked_files():
    try:
        out = subprocess.run(["git", "ls-files", "-z"], check=True, capture_output=True).stdout
    except (OSError, subprocess.CalledProcessError) as ex:
        print(f"[hygiene] git ls-files 실패: {ex}", file=sys.stderr)
        sys.exit(2)
    return [p for p in out.decode("utf-8").split("\0") if p and is_text_target(p)]


def describe_problem(ch):
    code = ord(ch)
    if (code < 0x20 and ch not in ALLOWED_CONTROLS) or code == 0x7F:
        return f"제어 문자 U+{code:04X}"
    if 0x80 <= code <= 0x9F:
        return f"C1 제어 문자 U+{code:04X} (인코딩 오인 의심)"
    name = INVISIBLE_NAMES.get(code)
    if name is not None:
        return f"보이지 않는 서식 문자 U+{code:04X} {name}"
    return None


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
            if ch.isprintable() and ch != MID_FILE_BOM:
                continue
            problem = describe_problem(ch)
            if problem is not None:
                problems.append(f"{path}:{line_no}:{col}: {problem}")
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
