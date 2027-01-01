"""Runs a command, and everything it starts, on a Windows desktop of its own.

    python -I tools/testbed/desk.py python -I tools/testbed/testbed.py launch
    python -I tools/testbed/desk.py bash some-script.sh

Windows gives the mouse, the keyboard and the foreground to one desktop at a time. A window on
another one cannot take a click, a key or the focus from whoever is working on this PC: it is not
in front of, behind or beside their windows, it is somewhere else. UI Automation and PrintWindow
reach it as usual, as long as they run there too, so the whole command goes and not the launcher
alone. `guard.py` goes along, for the one thing that can still reach that person: a keyboard left
with nobody. The desktop lasts while a program runs on it: a launcher that stays open is found again by
the next command that goes through here.
"""
import ctypes
import pathlib
import subprocess
import sys
from ctypes import wintypes as wt

NAME = "aoe3ml-tests"

user32 = ctypes.WinDLL("user32", use_last_error=True)
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
user32.CreateDesktopW.restype = wt.HANDLE
user32.CreateDesktopW.argtypes = [wt.LPCWSTR, wt.LPCWSTR, ctypes.c_void_p, wt.DWORD, wt.DWORD, ctypes.c_void_p]
kernel32.GetStdHandle.restype = wt.HANDLE
kernel32.SetHandleInformation.argtypes = [wt.HANDLE, wt.DWORD, wt.DWORD]
kernel32.WaitForSingleObject.argtypes = [wt.HANDLE, wt.DWORD]
kernel32.GetExitCodeProcess.argtypes = [wt.HANDLE, ctypes.POINTER(wt.DWORD)]


class StartupInfo(ctypes.Structure):
    _fields_ = [("cb", wt.DWORD), ("reserved", wt.LPWSTR), ("desktop", wt.LPWSTR), ("title", wt.LPWSTR),
                ("x", wt.DWORD), ("y", wt.DWORD), ("cx", wt.DWORD), ("cy", wt.DWORD), ("columns", wt.DWORD),
                ("rows", wt.DWORD), ("fill", wt.DWORD), ("flags", wt.DWORD), ("show", wt.WORD),
                ("reserved2_size", wt.WORD), ("reserved2", ctypes.c_void_p),
                ("stdin", wt.HANDLE), ("stdout", wt.HANDLE), ("stderr", wt.HANDLE)]


class ProcessInfo(ctypes.Structure):
    _fields_ = [("process", wt.HANDLE), ("thread", wt.HANDLE), ("pid", wt.DWORD), ("tid", wt.DWORD)]


def come_here():
    """Runs the script that calls it again on the tests' desktop, unless it is there. For one that sends
    messages to a window itself: Windows drops those from another desktop without a word, and the windows
    a loop thought it was closing piled up."""
    user32.GetThreadDesktop.restype = wt.HANDLE
    user32.GetUserObjectInformationW.argtypes = [wt.HANDLE, ctypes.c_int, ctypes.c_void_p, wt.DWORD, ctypes.c_void_p]
    name = ctypes.create_unicode_buffer(64)
    user32.GetUserObjectInformationW(user32.GetThreadDesktop(kernel32.GetCurrentThreadId()), 2, name, 128, None)
    if name.value != NAME:
        sys.exit(subprocess.run([sys.executable, "-I", __file__, sys.executable, "-I", "-u", *sys.argv]).returncode)


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    # GENERIC_ALL: made the first time, opened when it is already there.
    desktop = user32.CreateDesktopW(NAME, None, None, 0, 0x10000000, None)
    if not desktop:
        sys.exit(f"desk: Windows did not make the desktop (error {ctypes.get_last_error()})")
    start = StartupInfo(cb=ctypes.sizeof(StartupInfo), desktop=NAME, flags=0x100)  # STARTF_USESTDHANDLES
    for name, number in (("stdin", -10), ("stdout", -11), ("stderr", -12)):
        handle = kernel32.GetStdHandle(wt.DWORD(number & 0xFFFFFFFF))
        if handle:
            kernel32.SetHandleInformation(handle, 1, 1)  # inherited
        setattr(start, name, handle)
    made = ProcessInfo()
    line = ctypes.create_unicode_buffer(subprocess.list2cmdline(sys.argv[1:]))
    if not kernel32.CreateProcessW(None, line, None, None, True, 0x08004000, None, None,  # no console window, and
                                   ctypes.byref(start), ctypes.byref(made)):      # below normal: this PC is in use
        sys.exit(f"desk: could not start {sys.argv[1]} (error {ctypes.get_last_error()})")
    guard = pathlib.Path(__file__).with_name("guard.py")
    subprocess.Popen([sys.executable, str(guard)], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                     stderr=subprocess.DEVNULL, creationflags=0x08000000)  # no window; ends at once if one is running
    kernel32.WaitForSingleObject(made.process, 0xFFFFFFFF)
    code = wt.DWORD()
    kernel32.GetExitCodeProcess(made.process, ctypes.byref(code))
    sys.exit(code.value)


if __name__ == "__main__":
    main()
