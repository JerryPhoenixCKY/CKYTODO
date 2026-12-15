# Bundled typefaces

CKYTODO uses [Space Grotesk](https://github.com/google/fonts/tree/main/ofl/spacegrotesk) for English headings and body text and [Space Mono](https://github.com/google/fonts/tree/main/ofl/spacemono) for compact labels, search and time displays. The app loads these files locally. The optional Lemi font for Chinese text stays on the user's computer.

Both families are distributed under the SIL Open Font License 1.1. The Windows executable embeds [the Space Grotesk license](SpaceGrotesk-OFL.txt) and [the Space Mono license](SpaceMono-OFL.txt) with the fonts. The macOS app includes both licenses in its resources.

| Upstream Google Fonts file | Version | Git blob ID |
| --- | --- | --- |
| `ofl/spacegrotesk/SpaceGrotesk[wght].ttf` | 2.000 | `a1b2e6c26093066510a31147e7aec9abdc8d6c5e` |
| `ofl/spacemono/SpaceMono-Regular.ttf` | 1.003 | `1cfa3653dc8ddb7aa9f4ef1c9c581e9516137e6e` |
| `ofl/spacemono/SpaceMono-Bold.ttf` | 1.003 | `2c4f2682f915d988e7314544ff7c9e38c8c733f5` |

Space Mono files are unchanged. For compatibility with WPF, CKYTODO uses static instances of Space Grotesk at weights 400, 500, 600 and 700. These were generated with fontTools 4.64.0 using `varLib.instancer.instantiateVariableFont`. The name records, OS/2 weight and style flags, and head style flags identify each instance and group the four faces under Space Grotesk.
