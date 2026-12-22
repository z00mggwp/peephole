# Contributing

`powershell -ExecutionPolicy Bypass -File build.ps1 -Tests`, then `build\tests.exe`. Please keep to C# 5, because that is what the compiler in Windows knows. There are no dependencies, and there should be none. There is no network code, and there should never be any.

- `src/Uses.cs` reads the notes of Windows and knows what is odd about a program
- `src/History.cs` keeps them, `src/Watcher.cs` notices changes
- `src/window.xaml` and `src/MainWindow.cs` are the window, `src/Texts.cs` has all texts

`build\Peephole.exe --pictures build\pictures` draws the window with invented programs, without touching your data.
