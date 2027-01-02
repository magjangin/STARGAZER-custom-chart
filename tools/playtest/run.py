"""실기 자동 점검: 시험 곡을 만들어 게임 안에서 자동 연주하고, 게임이 쓴 노트 시각을 따로 계산한 값과 비교한다.

  python tools/playtest/run.py [--game "<게임 폴더>"] [--dll "<시험할 모드 DLL>"]

시험 곡에는 연음(5·7), 변박(채널 02), 변속(03·08), 정지(09)가 섞여 있다. 약 2분 걸리고 게임 창이 앞에 뜬다.
창이 뒤로 가면 게임이 스스로 일시정지하므로 끝날 때까지 다른 창을 누르지 않는다. 소리는 나지 않는다.
화면을 넘기고 연주하는 일은 모드 안의 무인 점검(설정 SmokeTest=true)이 한다. v1.8.15 이하의 DLL 에는 이 기능이 없다.
설정·시험 곡은 끝나면(실패해도) 원래대로 되돌린다. --dll 로 넣은 모드 DLL 만 남는다.
"""
import argparse, math, pathlib, random, re, shutil, struct, subprocess, sys, time, wave

EXE = 'Sixtar Gate STARGAZER.exe'
CONFIG = 'savecustomkey/config.txt'
MOD_DLL = 'STARGAZER custom chart.dll'
KEEP = ['savecustomkey/.game-fingerprint']
INFO = '곡 제목 : 000 playtest\n아티스트 : test\n난이도 : cosmic, stellar, void\ncosmic = 1\nstellar = 1\nvoid = 1\n'
MAX_ERROR_MS = 1.0


def make_song(folder):
    """BMS 를 쓰면서 노트 시각을 같은 순서로 따로 더해 간다(모드의 해석기를 쓰지 않는 독립 계산)."""
    r = random.Random(11)
    bpms, stops = {1: 97.5, 2: 133.33, 3: 222.2}, {1: 24, 2: 48, 3: 96}
    ratios = [0.875, 1.25, 0.75, 1 / 3, 0.9375]
    bpm, t, times = 150.0, 0.0, []
    lines = ['#PLAYER 3', '#TITLE 000 playtest', '#ARTIST test', '#BPM 150', '#PLAYLEVEL 1', '#LNTYPE 1',
             '#WAV01 normal.wav', '#WAV10 music.ogg']
    lines += [f'#BPM0{i} {v}' for i, v in bpms.items()] + [f'#STOP0{i} {v}' for i, v in stops.items()]
    for m in range(26):
        ratio = 1.0
        if m % 4 == 2:
            ratio = ratios[(m // 4) % 5]
            lines.append(f'#{m:03}02:{ratio}')
        g = r.choice([4, 5, 7, 8, 12, 16, 24])
        row = {c: ['00'] * g for c in ('03', '08', '09', '16', '11', '12', '13')}
        for k in range(g):
            if m > 1 and r.randrange(g * 2) == 0:
                bpm = r.randrange(90, 240)
                row['03'][k] = f'{bpm:02X}'
            if m > 1 and r.randrange(g * 2) == 0:
                i = r.randrange(1, 4)
                row['08'][k], bpm = f'0{i}', bpms[i]
            for lane in ('16', '11', '12', '13'):
                if m > 0 and r.randrange(6) == 0:
                    row[lane][k] = '01'
                    times.append(t)
            if m > 1 and r.randrange(g * 3) == 0:
                i = r.randrange(1, 4)
                row['09'][k] = f'0{i}'
                t += stops[i] / 192 * 240 / bpm
            t += ratio / g * 240 / bpm
        lines += [f'#{m:03}{c}:' + ''.join(v) for c, v in row.items() if any(x != '00' for x in v)]
    folder.mkdir()
    (folder / 'hwa2.bms').write_text('\r\n'.join(lines) + '\r\n', encoding='utf-8', newline='')
    (folder / 'info.txt').write_text(INFO, encoding='utf-8')
    for name, seconds in (('music.wav', int(t) + 6), ('normal.wav', 1)):
        with wave.open(str(folder / name), 'wb') as w:
            w.setparams((2, 2, 44100, 0, 'NONE', ''))
            w.writeframes(b''.join(struct.pack('<hh', *(int(2000 * math.sin(i * 0.03)),) * 2) for i in range(44100 * seconds)))
    return sorted(times)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--game', type=pathlib.Path, default=pathlib.Path(r'H:\steam\steamapps\common') / EXE[:-4])
    p.add_argument('--dll', type=pathlib.Path, help='Mods 에 넣고 시험할 모드 DLL (생략하면 지금 설치된 것)')
    p.add_argument('--timeout', type=int, default=200)
    a = p.parse_args()
    if EXE.lower() in subprocess.run(['tasklist'], capture_output=True, text=True, errors='replace').stdout.lower():
        sys.exit('게임이 이미 실행 중입니다. 끄고 다시 실행하세요.')
    song, notes = a.game / 'hwa' / '000 playtest', a.game / 'UserData' / 'playtest-notes.txt'
    log = a.game / 'MelonLoader' / 'Latest.log'
    if song.exists():
        sys.exit(f'{song} 가 이미 있습니다. 지난 점검이 남긴 것이면 지우고 다시 실행하세요.')
    saved = {f: f.read_bytes() if f.exists() else None for f in (a.game / x for x in [CONFIG, *KEEP])}
    if saved[a.game / CONFIG] is None:
        sys.exit(f'{CONFIG} 가 없습니다. 모드를 넣고 게임을 한 번 켜 주세요.')
    game = None
    try:
        expected = make_song(song)
        text = saved[a.game / CONFIG].decode('utf-8-sig')
        text = re.sub(r'(?mi)^[ \t]*SmokeTest[ \t]*=.*\n?', '', text).rstrip() + '\r\nSmokeTest=true\r\n'  # 옛 판의 설정 파일에는 이 줄이 없다
        (a.game / CONFIG).write_bytes(text.encode('utf-8-sig'))
        if a.dll:
            shutil.copy2(a.dll, a.game / 'Mods' / MOD_DLL)
        log.unlink(missing_ok=True)
        game = subprocess.Popen([str(a.game / EXE), '--melonloader.hideconsole'], cwd=a.game, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        end, seen = time.time() + a.timeout, ''
        while time.time() < end and game.poll() is None and not re.search(r'\[SmokeTest\] (PASS|FAIL)', seen):
            time.sleep(1)
            seen = log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''
        got = sorted(tuple(map(float, x.split()[1:])) for x in notes.read_text().splitlines()) if notes.exists() else None
    finally:
        if game and game.poll() is None:
            game.kill()
            game.wait(20)
        for f, b in saved.items():
            f.unlink(missing_ok=True) if b is None else f.write_bytes(b)
        shutil.rmtree(song, ignore_errors=True)
        notes.unlink(missing_ok=True)
    if got is None:
        print('\n'.join(seen.splitlines()[-8:]))
        sys.exit('FAIL 결과 화면까지 가지 못했습니다(위는 로그 끝부분).')
    if len(got) != len(expected):
        sys.exit(f'FAIL 노트 수가 다릅니다: 계산 {len(expected)}, 게임 {len(got)}')
    worst = max(abs(g[0] - e) * 1000 for g, e in zip(got, expected))
    missed = sum(g[1] != 0 for g in got)
    print(f'{"PASS" if worst <= MAX_ERROR_MS and not missed else "FAIL"} 노트 {len(got)}개, 시각 오차 최대 {worst:.3f}ms, 최고 판정이 아닌 노트 {missed}개')
    sys.exit(worst > MAX_ERROR_MS or missed > 0)


if __name__ == '__main__':
    main()
