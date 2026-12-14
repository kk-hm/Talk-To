# Building Talk-To

Use Windows x64 with .NET Framework 4.8 and the 64-bit C# compiler that ships with Windows. Run these commands from the repository root in PowerShell.

```powershell
.\src\build.cmd
```

The build produces `src\Talk-To.exe`. Copy the executable to a separate writable folder to run it. The fonts and license notices are embedded. The build needs no downloads.

## Tests

```powershell
.\src\build.cmd test
.\src\Check.exe
```

The tests use temporary libraries and write preview images to `src`. A successful run ends with `OK`.

## Files

- `Library.cs` contains the starter replies and handles JSON storage.
- `Picker.cs` and `Window.xaml` implement the user interface.
- `Reorder.cs` handles drag and drop.
- `WindowBridge.cs` registers global shortcuts and returns pasted text to the source window.
- `MakeIcon.cs` generates the icons. Rebuild them with `src\build.cmd icons`.
- `PackFonts.cs` bundles [Exo 2](https://github.com/googlefonts/Exo-2.0) under the [SIL Open Font License](Fonts/LICENSE.txt).
- The application code is covered by the [MIT License](../LICENSE).

The app loads the starter set only when neither a library nor a backup exists. Never include a personal `Data` folder in a release.
