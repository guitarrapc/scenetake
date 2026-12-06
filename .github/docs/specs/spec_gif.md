# GIF Output Specification

Status: **Implemented**

## Motivation

X, Reddit, and Zenn take GIFs, and Zenn takes no video. A GIF plays everywhere without a player. The frames that scenetake draws for mp4 become a GIF in one command, without a second tool such as agg.

## Scope

- `--format gif` on the scenario path writes the cast and `<stem>.gif`. The `gif` subcommand converts a cast ([spec_cli.md](spec_cli.md)).
- ffmpeg makes the GIF. Any build does: libx264 is not needed.

## What the GIF Shows

- **Frames.** The mp4 frames ([spec_mp4.md](spec_mp4.md)): frame `k` shows the screen at `k / fps`, with the SVG's loop, end hold, and fade-out. Fonts, color emoji, window chrome, background, opacity, and blur are as in the mp4. Emoji share the 256-color palette, so their gradients show in bands.
- **Frame rate.** `--fps` takes `1`–`50`, default `20`. A GIF stores delays in hundredths of a second, and browsers slow delays under 2 to 10, so 50 is the highest rate. At 20 every delay is 5. With `speed` above 1 and no `--fps`, the default is 20 × speed, rounded up, at most 50 ([spec_svg.md](spec_svg.md#playback-speed) → Playback speed). At 2x it is 40, with the frames and size of the 1x GIF.
- **Size.** The terminal's own size, never padded to 3:1. `--max-size` scales down to fit. `--size` makes an exact size or pads to a shape, as for mp4.
- **Loop.** The GIF loops (`NETSCAPE2.0`, no count) unless `render.loop`, `st:loop`, or `--no-loop` says it plays once. Then it has no loop extension and no fade-out, and stops on its final screen. A fade-out set anyway warns.
- **Warning.** A GIF over 3MB warns, since Zenn does not take it. The warning suggests a smaller `--font-size` (or a smaller `--size WxH`), a lower `--fps` for a full-screen program, and mp4 for X and Reddit.

## Encoding

scenetake draws the frames twice and pipes them to ffmpeg each time:

1. `palettegen=stats_mode=full`: one palette of up to 256 colors for the whole GIF, with one entry for transparency.
2. `paletteuse=dither=none:diff_mode=rectangle`: each frame on that palette. Only the changed rectangle is stored, and unchanged pixels are transparent.

- **Two passes.** One pass with `split` holds every frame in memory until the palette is known, about 1.4GB for one minute of 80×24 at 20fps.
- **One palette.** A terminal uses a few theme colors and their antialiased shades, so one palette loses little.
- **No dithering.** It speckles flat backgrounds and text edges. A gradient background bands a little instead.
- The palette and the GIF are temporary files next to the output until ffmpeg succeeds, as for mp4. Ctrl+C removes them.

## Lessons Learned

- **Scaling a GIF down can make it larger.** Scaled text gets blended colors that compress worse, and it blurs. A smaller `--font-size` draws small text sharply, so the warning and the help suggest it, not `--max-size`.
- **Frame rate matters little for typing**, since an unchanged frame costs a few bytes. It matters for a full-screen program, which changes every frame. Such recordings belong in mp4.

## Alternatives Not Chosen

| Idea | Why not |
|---|---|
| Own GIF encoder | Several hundred lines to keep. ffmpeg is already needed for mp4. |
| Drop unchanged frames (`mpdecimate`) | They cost a few bytes. Dropping the last ones drops the end hold, since the last delay comes from the last frame. |
| Dithering (`sierra2_4a`) | It speckles text edges and flat backgrounds. |
