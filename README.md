# GameCache Cleaner

A small Windows program that clears video card shader caches and old temp files, so games and the graphics driver can build fresh ones.

One button. It shows what it found before you clean, and what it deleted or skipped afterward.

![The main window, listing each cache with its size](images/scan.png)

## Download

1. Go to [Releases](https://github.com/MaderaWorks/GameCache-Cleaner/releases/latest) and download the zip.
2. Unzip it and run `GameCacheCleaner.exe`. There is nothing to install.

Works on Windows 10 and 11. Windows may show "Windows protected your PC" because the program is not signed with a paid certificate. If you are comfortable with that, choose **More info**, then **Run anyway**. You can also read the source code here and build it yourself.

## Using it

1. Close your games.
2. Run the program. Scanning changes nothing.
3. Untick anything you want to keep, then press **Clean**.

![The results window, showing files deleted, files skipped and space recovered](images/results.png)

*Screenshots show test data.*

## When it helps

It can help with stutter, flickering, bad textures or crashes caused by a damaged or outdated shader cache, often after a driver update.

It does not make a video card faster. The first launch of each game afterward may be slower, or stutter for a while, as shaders are rebuilt. Use it when something is wrong or space is short, not every day.

## What it cleans

| Item | Details |
| --- | --- |
| DirectX shader cache | The Windows cache used by every video card |
| NVIDIA, AMD and Intel shader caches | Saved by each graphics driver |
| Graphics temp files | DirectX and driver leftovers in your temp folder |
| Windows temp files | Your own temp files, only if older than 7 days |
| Game shader caches | Steam and Unreal Engine. Off until you tick it |

## What it leaves alone

- Saved games, game settings, installed games, drivers and Windows files are not on its list.
- Files that are in use, read-only or marked as system files are skipped and reported.
- It does not follow folder links, ask for administrator rights, close programs or use the internet.

Deleted files do not go to the Recycle Bin.

## Building it yourself

It is written in C# with Windows Forms. Download the code and run `source\build.bat`, which uses the compiler already included with Windows.

## License

[MIT](LICENSE)
