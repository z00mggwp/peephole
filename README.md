> **Note:** This project is no longer actively developed. The code and releases stay available.

# Peephole

[![CI](https://github.com/z00mggwp/peephole/actions/workflows/ci.yml/badge.svg)](https://github.com/z00mggwp/peephole/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/z00mggwp/peephole)](https://github.com/z00mggwp/peephole/releases/latest)

**Which program used your microphone or camera, and when? Windows knows. Peephole shows it.**

[Türkçe](README.tr.md) · [Download](https://github.com/z00mggwp/peephole/releases/latest/download/Peephole.exe) (one file, about 70 KB, Windows 10 and 11)

![A program in a temporary folder is listening: a red eye, a timeline of the day, and a list of programs](docs/now.png)

- **It works at once.** Windows has already written down when each program last used the microphone, the camera, your location or the screen. You see it on the first start.
- **It remembers.** Windows only keeps the *last* time for each program. Peephole keeps every time from the first start on, for 90 days.
- **It tells you** as soon as a program starts to listen or watch: every time, only for programs that never did it before, or not at all.
- **It points at strange ones**, such as a program that runs from a temporary folder or whose file is gone.
- **It stays small.** No installation, no administrator, no driver. It never goes to the internet: there is no network code in it. It sleeps until Windows writes something down.

With [Scoop](https://scoop.sh):

```
scoop bucket add z00 https://github.com/z00mggwp/scoop-bucket
scoop install z00/peephole
```

## Use

Download [`Peephole.exe`](https://github.com/z00mggwp/peephole/releases/latest/download/Peephole.exe) and start it. The file is not signed, so Windows may ask: *More info*, then *Run anyway*. Closing the window leaves it running next to the clock.

```
Peephole --list   print everything; the exit code is 1 while the microphone or camera is in use
Peephole --csv    the same as CSV
Peephole --tray   start without a window
```

The history is a text file: `%APPDATA%\Peephole\history.csv`.

## What it cannot see

- It shows **what Windows writes down**. A program that goes around Windows, with a driver of its own for example, is not in there. Peephole is not a virus scanner, and an empty list is no proof.
- It sees **that** the microphone was used, not what for.
- It **does not block** anything. The button *Permissions in Windows* opens the place where you can do that.
- For screen recording, Windows only writes down programs that use its newer way of capturing.
- Between two starts of Peephole, only the last use of each program is known. Turn on *Start with Windows* to miss nothing.

## Build

No SDK is needed. The compiler is part of Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Tests
build\tests.exe
```

[MIT](LICENSE) · [Contributing](CONTRIBUTING.md) · [Changes](CHANGELOG.md)
