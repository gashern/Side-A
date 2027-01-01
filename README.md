# Side A

Side A is an open-source music player and MP3 converter for **64-bit Windows**. It combines a local library, playlists, recording search, and batch conversion in a C# desktop app built with WPF.

**[Download Side A 0.9.0 for Windows](https://github.com/gashern/Side-A/releases/download/v0.9.0/Side-A-0.9.0-Windows.zip)** · [Release notes and checksum](https://github.com/gashern/Side-A/releases/tag/v0.9.0) · [GPL-3.0-only](LICENSE)

Extract the entire ZIP and open `Side A.exe`. Keep the DLLs and the `Tools` folder beside it. The portable build is unsigned and requires .NET Framework 4.8 and the Microsoft Edge WebView2 Runtime.

## Start with your library

1. Open **Library** and drag in audio or video files. To try the app without your own files, press **F1** and choose **Load test tones**.
2. Click **Play all** to play the visible songs in order. Right-click a song for **Play next**, **Add to queue**, or **Add to playlist**. Queue changes preserve the current track and playback position.
3. Drag songs to reorder a playlist or the queue. Open **Queue** and choose **Save as playlist** to keep the full playing order.
4. To convert local files, check the songs, choose **MP3 export**, set the destination and bitrate, then click **Export MP3**.

## Search and save recordings

Use **Combined** to search by artist and title or paste a YouTube video link. You can preview a result, prioritize studio recordings, hide live performances, covers and remixes, and edit tags before saving. The separate **YouTube** and **Song search** tabs are also available.

**Auto list** accepts one search or video link per line. It uses the first visible match for a search. Version labels are estimates, so preview the result or use a direct link when the exact recording matters. After a stop or restart, choose **Resume** to continue. An interrupted transfer starts again from the beginning.

Only save media you own or have permission to download and convert using the chosen method. Online search, playback, and downloads depend on the provider and may be unavailable.

See the [quick start guide](work/Quick%20start.txt) for keyboard shortcuts, metadata matching, and troubleshooting.

## Build and run

Use PowerShell on 64-bit Windows with .NET Framework 4.8, the Windows 10 or 11 SDK, and the Microsoft Edge WebView2 Runtime. Run these commands from the repository root.

```powershell
.\work\src\Build.ps1
& '.\work\bin\Side A.exe' --library
```

The first build needs internet access. The scripts fetch the pinned WebView2 SDK, yt-dlp, and FFmpeg packages, check the downloads, and copy the runtime files to `work\bin`. Keep the DLLs and `Tools` folder beside `Side A.exe`. To start on the combined search screen, use `--combined` instead of `--library`.

## Run local checks

After building, run the following in the same directory.

```powershell
.\work\src\Build.ps1 -Check
.\work\bin\Check.exe work\qa\core01 work\qa\short.mp4 work\qa\audio.m4a
.\work\qa\SongMenuTest.ps1 -Name menu01
```

Use fresh test folder names on subsequent runs. These checks use generated tones, silent audio, and an isolated test library. The [build notes](work/Build%20notes.txt) cover the remaining tests, optional online checks, and source layout.

## Local data and dependencies

- Side A stores library paths, playlists, preferences, Auto list progress, and history in `%LOCALAPPDATA%\Side A\Library.xml`. Back it up with the app closed. Playlists reference files on disk, so back up your media separately.
- Online lookups can send search terms or recording IDs to YouTube, MusicBrainz, or Apple's iTunes Search API. Offline search uses cached results and your library.
- The app uses Windows codecs for local conversion and separate yt-dlp, FFmpeg, and FFprobe executables for online transfers. See the [media tool notices](work/src/Tools.txt) and [build script](work/src/Build.ps1) for versions and dependencies.

## License

Side A is licensed under the [GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`). You may use, modify, and redistribute Side A under those terms. If you distribute a modified version, keep it under GPLv3. If you distribute binaries, make the corresponding source available as the license requires.

Third-party components retain their own licenses. The Windows ZIP includes the WebView2 license and notices alongside the app and the [media tool notices](work/src/Tools.txt) in the `Tools` folder.
