"""Gives the keyboard back to the window that had it, if a test ever leaves it with nobody.

`desk.py` starts one of these, and it ends by itself once nothing runs on the test desktop. A window
there cannot take the keyboard, but about once in a thousand programs started Windows takes it from
the window in front and hands it to nobody, and whoever was typing types into nothing until they
click. This PC has no protection against that either (its foreground lock timeout is 0). Here it
lasts a quarter of a second.
"""
import ctypes
import sys
import time
from ctypes import wintypes as wt

import desk

NOBODY_FOR = 0.25  # going from one window to another leaves a gap too, much shorter than this
user32, kernel32 = desk.user32, desk.kernel32
user32.GetForegroundWindow.restype = wt.HWND
user32.SetForegroundWindow.argtypes = [wt.HWND]
user32.IsWindowVisible.argtypes = [wt.HWND]
user32.IsIconic.argtypes = [wt.HWND]
user32.OpenDesktopW.restype = wt.HANDLE
user32.OpenDesktopW.argtypes = [wt.LPCWSTR, wt.DWORD, wt.BOOL, wt.DWORD]
user32.CloseDesktop.argtypes = [wt.HANDLE]


def in_use():
    """The test desktop exists for as long as a program runs on it."""
    desktop = user32.OpenDesktopW(desk.NAME, 0, False, 1)
    if desktop:
        user32.CloseDesktop(desktop)
    return bool(desktop)


def main():
    kernel32.CreateMutexW(None, False, "aoe3ml-tests-guard")
    if ctypes.get_last_error() == 183:  # ERROR_ALREADY_EXISTS: another one is at it
        return
    owner, lost, seen, looked = user32.GetForegroundWindow(), None, time.monotonic(), 0
    while True:
        now, front = time.monotonic(), user32.GetForegroundWindow()
        if front:
            # Alt+Tab's own window is the front one for a moment, and it is never one to go back to.
            owner, lost = front if user32.IsWindowVisible(front) else None, None
        elif lost is None:
            lost = now
        elif lost and now - lost > NOBODY_FOR:
            if owner and user32.IsWindowVisible(owner) and not user32.IsIconic(owner):
                user32.SetForegroundWindow(owner)
            lost = 0  # once: with the PC locked nobody has it either, and that is right
        if now - looked > 2:
            looked = now
            if in_use():
                seen = now
            elif now - seen > 20:
                return
        time.sleep(0.01)


if __name__ == "__main__":
    sys.exit(main())
