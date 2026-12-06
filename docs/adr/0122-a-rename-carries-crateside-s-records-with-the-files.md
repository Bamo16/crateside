# 0122 - a rename carries crateside's records with the files

- Status: Accepted
- Date: 2026-12-06
- Follows [ADR 0043](0043-a-borrowed-warp-is-finished-and-says-where-it-came-from.md) and [ADR 0091](0091-a-saved-clip-with-warp-off-carries-the-marker-pair-live-writes.md).
- Tracked by [#255](https://github.com/Bamo16/crateside/issues/255).

## Context

Crateside's records about a sidecar (written warps, saved warps, retypes, awaited Live analyses,
transient origins) are keyed by the stem's path. A rename moved the `.asd` but not its records, and
the written-warp store forgets entries whose sidecar is gone. The sidecar then read as the user's
own warp, and staging marked 72 stems of renamed tracks as Warped.

## Decision

- **A move or rename of a stem carries every record with it** (`WarpRecords.Moved`), in the track
  rename and in the staging-to-library move. The move keeps the sidecar's size and write time, so the
  record stays valid. A record that borrowed from the moved stem now names its new path.
- **A one-time repair at start** (`RenameRecordRepair`, marked done by `rename-record-repair.done`)
  restores records for staged stems of renamed tracks that have none: a clip with Warp off and the
  marker pair at 0 s is recorded as unwarped; a warp written before the rename and within five
  minutes after the stem landed is recorded as the auto warp. Anything else stays the user's and is
  listed in one log line.
