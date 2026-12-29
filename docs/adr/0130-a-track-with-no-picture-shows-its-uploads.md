# 0130 — A track with no picture anywhere shows its upload's own

- Status: Accepted
- Date: 2026-12-23
- Adds a last source to the cover order of [ADR 0118](0118-release-year-label-and-cover-are-filled-from-musicbrainz.md).

## Context

A track's cover is the picture embedded in its audio, else the MusicBrainz cover. Measured on
2026-12-20: 5 of 625 kept sources carry no embedded picture and have no MusicBrainz cover, though a
fresh download of the same upload embeds a 544 px one. A track with no audio on disk has nothing to
read at all.

## Decision

- **Only when nothing else gives a picture.** crateside asks yt-dlp (the one StemForge reports) for
  the upload's metadata, no audio, and fetches the largest square picture of 300 to 1200 px, else
  the video's thumbnail.
- **StemForge has no command that returns the picture alone**, which is why crateside asks itself, as
  it does to list a playlist. A StemForge command would replace this.
- **Kept in the covers folder** as `<track>.upload`, and read like any other picture file.
- **A "no picture" answer is remembered; a failure is not.** A failed request is retried after
  10 minutes. Stamps written before this decision are looked at once more.

## Amendment 2026-12-28: StemForge gets the picture

StemForge 0.8.0 has `stemforge-cli cover <video> <path> --json`, so crateside's own fetch (yt-dlp's
metadata and an HTTP request) is gone, as the second point above said it would be. The picture is the one
`download` would embed: the square music art where there is one, else the video's thumbnail, and crateside
keeps it as written. The command exits 1 for both failures and says which in `reason`: `NoPicture` is
remembered; `Failed`, an answer that cannot be read and a StemForge without the command are not, and are
asked again after 10 minutes. A video that is gone reports `Failed`, so it is asked again while its cover is
looked for.
