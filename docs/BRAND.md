# Fix My Vid identity

The mark combines two opposing frame brackets with an ascending signal. The brackets identify a video frame, and the signal suggests picture correction. Use the blue signal and light brackets for the app header, installer and project cover. Use the monochrome mark in quiet interface states.

| Token | Color | Use |
| --- | --- | --- |
| Base | `#111315` | Workspace |
| Panel | `#171A1E` | Icon tile |
| Raised | `#1F2329` | Interactive surface |
| Divider | `#2A2F37` | Thin rules and large icon outline |
| Light | `#EDF0F3` | Brackets and primary text |
| Blue | `#3B82F6` | Mark signal |

The desktop studio uses a lighter accent for controls. See [the WPF palette](../src/FixMyVid.Desktop/Themes/Tokens.xaml) for the application colors.

| Studio token | Color | Use |
| --- | --- | --- |
| AppBackground | `#15171B` | Library and navigation |
| Surface | `#1C1F24` | Inspector |
| SurfaceRaised | `#252930` | Inputs and hover feedback |
| Divider | `#32363E` | Rows and section boundaries |
| TextPrimary | `#EEF0F4` | Headings and values |
| TextMuted | `#ACB5C4` | Supporting details |
| Accent | `#8BBAFF` | Primary action, changed tracks and active selection |
| SelectionSurface | `#202F46` | Selected row |

Keep the mark square. On the 16-unit grid, the brackets sit about 3.5 units from the edge. For stand-alone placement, leave at least 2 additional units of clear space around the tile and preserve the existing space between the bracket and signal. Pair the symbol with **Fix My Vid** in Segoe UI Semibold where a label is needed.

## Assets and regeneration

- The [desktop icon](../src/FixMyVid.Desktop/FixMyVid.ico) includes 16, 24, 32, 48, 64, 128 and 256 px frames. The 16 and 24 px frames use heavier strokes and omit the tile outline. The 256 px frame is PNG, and the smaller frames use 32-bit DIB.
- [WPF icons](../src/FixMyVid.Desktop/Themes/Icons.xaml) define `BrandMark` and `BrandMonochrome`. The [repository mark](images/fixmyvid-mark.png) and the [installer header](../installer/assets/FixMyVid-wizard.png) use the original asset palette.
- Regenerate the icon and the PNGs with `python tools-preparation/generate-brand.py`. The generator requires Pillow. The generated assets are checked in, so the desktop build and installer can use them directly.

## Refresh a stale Windows icon

Close Fix My Vid, unpin the old taskbar entry, and reinstall the updated build to recreate its shortcuts. Launch Fix My Vid from Start and pin that entry again. If Explorer still shows the old icon, restart **Windows Explorer** from Task Manager after any file copies finish, or sign out and back in. The executable and Start-menu shortcuts share the Windows identity `Fabre14.FixMyVid.Desktop`.
