<p align="center">
  <img src="docs/banner.png" alt="sayorcons, any style for every shortcut">
</p>

<p align="center">
  make ur own icons for every windows shortcut, in any style u want.<br>
  dark, glass, colorful, minimal, whatever. every app keeps its own logo.
</p>

<p align="center">
  the program itself is sayori themed, ur icons don't have to be.
</p>

<p align="center"><sub>made with claude. claude manages the file uploads here.</sub></p>

<p align="center">
  <a href="https://github.com/gorinorisayori/sayorcons/releases/latest"><b>download</b></a> &nbsp;·&nbsp;
  <a href="#styles">styles</a> &nbsp;·&nbsp;
  <a href="#workshop">workshop</a> &nbsp;·&nbsp;
  <a href="#good-to-know">good to know</a>
</p>

<p align="center">
  <img src="docs/cut.gif" alt="icons getting cut and swapped one by one">
</p>

## get it

1. download `sayorcons.exe` from [releases](https://github.com/gorinorisayori/sayorcons/releases/latest)
2. open it. it's one file for windows 10 / 11, nothing to install
3. pick a style, tick the icons u want, hit apply

changed ur mind? hit "put originals back" and they're exactly how they were.

> windows might say "unknown publisher" cuz the exe isn't signed. if u don't trust it, [build it urself](#build-it), it takes one command.

## what it looks like

![the whole window with pink glass icons](docs/pink-glass.png)

## styles

![all the built in styles](docs/styles.png)

pick one and change whatever u want. it works like a drawing app with 3 layers, each one has its own opacity and on/off eye:

| layer | what's in it |
| --- | --- |
| **tint + effects** | tint, hue, saturation, contrast, sparkles, scanlines, grain, dark edges |
| **logo** | recolor, size, rotate, move, flip, outline, glow, shadow |
| **bg / glass** | 10 shapes, frosted or liquid glass, colors, 6 patterns, border, shadow, ur own pic |

any icon can also have its own style, so the rest stays the same.

## fix the cut

![painting on an icon to fix its cut](docs/brush.png)

sayorcons cuts the logo out of game covers by itself, and puts a lil "!" on the ones it's not sure about. for those there's a brush: bring parts back, erase leftovers, or do a whole color area in one click. u can also just give it ur own pic.

## .rope files

a `.rope` is a whole style in one lil text file: every setting, a name, who made it and a preview pic.

- **import:** hit import .rope, or drag the file onto the window
- **export:** hit export .rope, then send the file to whoever u want

if a `.rope` is broken, sayori gets grumpy and tells u what went wrong. nothing on ur pc changes.

## workshop

![the workshop with featured styles](docs/workshop.png)

styles from other ppl, right inside the program. hit "get it" and it's in ur ropes.

wanna add urs? [here's how](workshop/README.md).

## good to know

- it only changes shortcuts (`.lnk` and `.url`) and which taskbar button they go with, never the programs themselves
- store apps (like calculator) and plain `.exe` files don't come with a shortcut. "add an app" makes one on ur desktop, or drag the `.exe` onto the window
- the taskbar only shows new pics after u hit "refresh it" (it restarts explorer, so open folder windows close). no repinning needed
- store apps need a tiny bit more: hit apply while the app's open and it changes right away. after that pin its new shortcut and open it from there, cuz opened any other way it has its normal icon
- icons can go up to 150%, but windows gives each one a fixed square, so the edges get cut off when they're too big
- it can't change the start button. "save icons as pngs" gives u the pics for other tools
- windows asks for permission if a shortcut is shared by every user on the pc
- it only goes online when u open the workshop, and only talks to github
- its files are in `%USERPROFILE%\.sayorcons`. put the originals back before u delete that folder. shortcuts it made for store apps stop working without it
- want the ddlc fonts in it? download riffic free and aller, then drag the zips onto the window

## build it

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

it uses the c# compiler that already comes with windows. add `-Test` to test the engine, or run `test\shots.ps1` to click through the whole window. both only touch copies of ur shortcuts.

## credits

the program's look is fan made. it's not made by or connected to team salvato.

doki doki literature club, sayori and her room belong to [team salvato](https://teamsalvato.com). the other art belongs to the ppl who drew it. if something here is urs and u want credit or want it gone, open an issue.

made by [gorinorisayori](https://github.com/gorinorisayori) with [claude](https://claude.com/claude-code). claude also manages the file uploads on this repo.
