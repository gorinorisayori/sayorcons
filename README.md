# sayorcons

a sayori themed program that gives all ur windows shortcuts new icons. every app keeps its own logo, u pick how it looks.

![sayorcons](docs/pink-glass.png)

## get it

1. grab `sayorcons.exe` from [releases](https://github.com/gorinorisayori/sayorcons/releases)
2. open it. nothing to install, it's one file (windows 10 / 11)
3. pick a style, tick the icons u want, hit apply

windows might say "unknown publisher" cuz the exe isn't signed.

## what it does

- frosted glass, liquid glass, 10 shapes, 6 patterns, tint, glow, outlines, sparkles, scanlines n more
- 3 layers like a drawing app: bg / glass, logo, tint + effects. each has its own opacity and on/off
- cuts the logo out of game covers by itself, and flags the ones it can't do cleanly
- "fix the cut": paint parts back in or erase them, like canva's bg remover
- any icon can have its own style or its own pic
- puts the originals back whenever u want, exactly how they were

## .rope files

a `.rope` is one lil text file with a whole style in it: every setting, a name, who made it and a preview pic. drag one onto the window to import it, or hit export to share urs.

## workshop

![workshop](docs/workshop.png)

styles from other ppl, right inside the program. wanna add urs? see [workshop](workshop/README.md).

## good to know

- it only changes shortcuts (`.lnk` and `.url`), never the programs themselves
- the start button and apps that are pinned without a shortcut can't be changed. "save icons as pngs" gives u the pics for other tools
- the taskbar needs a refresh to show new icons, there's a button for it. it restarts explorer, so open folder windows close
- it only goes online when u open the workshop, and it only talks to github
- its stuff lives in `%USERPROFILE%\.sayorcons`. put the originals back before deleting that
- got the riffic + aller fonts? drag them onto the window and it uses them

## build it

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

uses the c# compiler that already comes with windows. add `-Test` to run the engine test, and `test\shots.ps1` clicks through the whole window. both only touch copies of ur shortcuts.

## credits

fan made, not made by or connected to team salvato. doki doki literature club, sayori and the room background belong to [team salvato](https://teamsalvato.com). the other pics belong to the artists who drew them. if one is urs and u want it gone or credited, open an issue.

made with claude.
