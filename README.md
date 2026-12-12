<img src="src/TuneLift/Assets/TuneLift.png" width="96" alt="TuneLift icon">

# TuneLift

A Windows desktop app that exports music from your iTunes library to any folder, with the folder structure and file names you choose. Built with .NET 10, Avalonia and Fluent Design.

The interface is available in English and Russian. It follows the system language, and you can switch it in the app.

## Download

Get the latest version from [Releases](https://github.com/MintCarasique/TuneLift/releases):

- `TuneLift-…-setup.exe` installs the app. Administrator rights aren't needed.
- `TuneLift-…-portable.exe` runs without installation.

Neither needs .NET. The files aren't code-signed, so Windows SmartScreen may warn you the first time you run them. You can compare them with the checksums in `SHA256SUMS.txt`.

## Features

- **Reads iTunes directly** through its COM interface. If iTunes isn't running, TuneLift starts it and closes it once the library is loaded.
- **Opens library XML files** exported from iTunes (*File → Library → Export Library…*), so iTunes doesn't have to be installed.
- **Exports playlists or individual tracks**, with search and sorting.
- **Names files your way**, using a preset or your own template.
- **Handles existing files** by skipping them, replacing them or keeping both.
- **Creates an M3U8 playlist** with relative paths, if you want one.
- **Reports every track that wasn't copied**, and why.

Your iTunes library is only read. Tracks are copied, never moved, and an export never overwrites a file that belongs to the library.

## Requirements

- 64-bit Windows 10 or 11
- iTunes for Windows, or a library XML file

## Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/TuneLift
```

Run the tests:

```powershell
dotnet test
```

Publish a single executable that doesn't need .NET installed:

```powershell
dotnet publish src/TuneLift -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

### Releases

GitHub Actions tests every push and pull request, then builds the installer and the portable version. They are attached to the workflow run as an artifact.

To publish a release, push a version tag:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

## File name templates

Choose **Custom template** and combine the tokens below. A slash creates a folder, and the file extension is added automatically.

| Token | Value |
| --- | --- |
| `{title}` | Track title |
| `{artist}` | Track artist |
| `{albumartist}` | Album artist, or the track artist if it is empty |
| `{album}` | Album |
| `{track}` | Track number, such as `03`, or `2-03` for multi-disc albums |
| `{disc}` | Disc number |
| `{year}` | Year |
| `{genre}` | Genre |
| `{n}` | Position in the playlist, padded with zeros |

For example, `{albumartist}/{year} - {album}/{track} {title}` gives `Daft Punk/2001 - Discovery/01 One More Time.mp3`.

If the year, genre, disc or track number is missing, the separator after it is dropped too. Characters that Windows doesn't allow in file names are replaced with `_`.

## Limitations

- Tracks that exist only in iCloud can't be exported until you download them in iTunes.
- Files protected with FairPlay DRM (`.m4p`) are copied as they are and won't play outside Apple software.
- Audio is not converted, and tags are not changed.
- Videos and podcasts are left out.

## Adding a language

1. Copy `src/TuneLift.Core/Resources/Strings.resx` to `Strings.<code>.resx` in the same folder, for example `Strings.de.resx`, and translate the values.
2. Add the language to `Languages` in `src/TuneLift/MainViewModel.cs`.

## Project structure

| Path | Contents |
| --- | --- |
| `src/TuneLift.Core` | Library readers, file name templates, the export itself and translations |
| `src/TuneLift` | Avalonia user interface |
| `tests/TuneLift.Core.Tests` | Unit tests |
| `installer` | Inno Setup script |

## License

[MIT](LICENSE)

TuneLift is not affiliated with Apple Inc. iTunes is a trademark of Apple Inc.
