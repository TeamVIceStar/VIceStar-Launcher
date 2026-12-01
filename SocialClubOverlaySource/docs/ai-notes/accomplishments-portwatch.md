# Accomplishments and PortWatch VI data

The Accomplishments navbar page is a scrollable status dashboard, not an in-game achievement integration yet. Its UI and scrollbar are in the `activeNav == 1` branch of `DrawNavPage` and `OnMouseClick` in `Program.cs`.

The local snapshot is [`portwatch-status.json`](../../portwatch-status.json). It currently records:

- AMD listing status
- NVIDIA public-race status
- reported EXE release date
- tracker milestone notes
- source/disclaimer text

The data was based on the PortWatch VI project supplied by the user: [github.com/4lwayz/portwatch-vi](https://github.com/4lwayz/portwatch-vi). That repository is the source for future refreshes; it is **not vendored** into this project. The JSON is a project-local snapshot, not a live network connection. Update its values and `updated` field when refreshing. Preserve the disclaimer that tracker reports are community claims and are not independently confirmed.

To improve the page, deserialize the JSON into a typed status model instead of embedding copy in the drawing branch, then render build records/progress as a scrollable detail list. Keep sourced facts distinct from estimates and include a source URL or commit/date with each refreshed snapshot. Do not invent FPS, GPU, stability, or story-progress values when the source does not supply them.

For actual in-game achievements, add a separate provider adapter and map returned achievement records into this page; none exists today.
