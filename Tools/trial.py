"""Starts this copy of the game to look after something while somebody works at the same machine.

    python Tools/trial.py [--seconds 60] [--frames 900] [--size 1280x720] [--headless] [more for the engine] -- [--training | --alone --hunt]

The quickest way in is "-- --training": the training ground, without the island, so nothing has to be raised first. Foes are called there by hand.
"-- --alone --hunt" raises the whole island and puts the hero before the first guardian.

It runs in a plain window on the second screen, never takes the focus or the mouse, is silent, opens no console, and keeps
its saves, finds and logs in a folder of its own, so nobody's real ones are touched. Without a second screen it runs headless.
At the end it prints what the game has said. Fails with 1 if there was an error in it, with 124 if it had to be stopped.
"""
import ctypes, os, re, subprocess, sys, tempfile
from ctypes import wintypes
from pathlib import Path

ENGINE = os.environ.get('GODOT', r'C:\Godot\Godot4_8_0\Godot_v4.8-stable_mono_win64.exe')
HOME = Path(__file__).resolve().parent.parent


def second_screen():
    """Number and place of a screen that is not the main one, the way the engine counts: from the left upper corner of all
    screens together. None if there is only one."""
    user = ctypes.windll.user32
    user.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))  # real pixels
    found = []
    kind = ctypes.WINFUNCTYPE(ctypes.c_int, wintypes.HMONITOR, wintypes.HDC, ctypes.POINTER(wintypes.RECT), wintypes.LPARAM)

    def see(_monitor, _dc, rect, _data):
        r = rect.contents
        found.append((r.left, r.top, r.right, r.bottom))
        return 1

    user.EnumDisplayMonitors(None, None, kind(see), 0)
    left, top = min(f[0] for f in found), min(f[1] for f in found)
    for number, f in enumerate(found):
        if f[:2] != (0, 0): return number, f[0] - left, f[1] - top, f[2] - left, f[3] - top  # the main one always starts at 0, 0
    return None


def main():
    words = sys.argv[1:]
    cut = words.index('--') if '--' in words else len(words)
    engine, game = words[:cut], words[cut + 1:]

    def take(name, usual):
        if name not in engine: return usual
        at = engine.index(name)
        value = engine[at + 1]
        del engine[at:at + 2]
        return value

    seconds, frames, size = float(take('--seconds', 60)), take('--frames', '900'), take('--size', '1280x720')
    headless = '--headless' in engine
    if headless: engine.remove('--headless')
    wide, high = map(int, size.split('x'))

    # The engine keeps everything of a user below this. The game reads trial.cfg from there, see project_settings_override.
    data = Path(tempfile.gettempdir()) / 'unblessed-trial' / HOME.name
    own = data / 'Godot' / 'app_userdata' / 'The Unblessed'
    own.mkdir(parents=True, exist_ok=True)
    (own / 'trial.cfg').write_text(f'[display]\n\nwindow/size/mode=0\nwindow/size/no_focus=true\nwindow/size/window_width_override={wide}\nwindow/size/window_height_override={high}\n', encoding='utf-8')
    log = own / f'trial-{os.getpid()}.log'

    screen = None if headless else second_screen()
    if screen:
        number, left, top, right, bottom = screen
        place = ['--windowed', '--resolution', size, '--screen', str(number), '--position', f'{(left + right - wide) // 2},{(top + bottom - high) // 2}']
    else:
        place = ['--headless']
        if not headless: print('no second screen: headless')

    run = subprocess.Popen([ENGINE, '--path', str(HOME), *place, '--audio-driver', 'Dummy', '--log-file', str(log), '--quit-after', frames, *engine, '--', '--trial', *game],
                           env={**os.environ, 'APPDATA': str(data)}, creationflags=subprocess.CREATE_NO_WINDOW, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        code = run.wait(seconds)
    except subprocess.TimeoutExpired:
        run.kill()  # only ever the one started here
        run.wait()
        code = 124
    said = log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''
    log.unlink(missing_ok=True)
    sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    print(said.strip())
    print('exit', code)
    return code or int(bool(re.search(r'^(SCRIPT |SHADER |USER )?ERROR:', said, re.M)))


if __name__ == '__main__':
    sys.exit(main())
