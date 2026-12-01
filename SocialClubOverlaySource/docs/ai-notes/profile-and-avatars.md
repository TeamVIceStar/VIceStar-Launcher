# Profile, persistence, and avatars

## Shared profile

`UserProfile` is the profile schema in `Program.cs`. The app reads and writes:

`%LOCALAPPDATA%\ViceStar\SocialClubOverlay\profile.json`

This location is shared between titles and both build variants. It contains the display name, status, avatar category/index/path, privacy values, RPC toggle, game options, and last selected game. The profile icon is drawn in `DrawNav`; `DrawAvatar` resolves the stored selection.

## Built-in avatar categories

Put image files (`.png`, `.jpg`, `.jpeg`, or `.bmp`) in the matching shipped folder:

- `Avatars/Rockstar/`
- `Avatars/Grand Theft Auto VI/`
- `Avatars/Grand Theft Auto V/`
- `Avatars/Grand Theft Auto IV/`

The category drop-down in Change Avatar uses these names plus `Custom`. The gallery enumerates all files and scrolls. Thumbnail drawing uses aspect-fit, so it should not stretch source images.

Avatar picks are drafts. Clicking a thumbnail only updates the large confirmation preview. `Submit` commits category and image to `profile.json` and changes the navbar profile picture.

## Custom avatar ring

Click the orange plus tile and choose an image. The app copies it into `%LOCALAPPDATA%\ViceStar\SocialClubOverlay\Avatars\Custom`. The Custom gallery shows up to ten recent saved images plus a persistent plus tile. When an eleventh image is added, the oldest file is removed, leaving the most recent ten. Select a thumbnail and click `Submit` to make it the active avatar. Custom uploads stay out of the installed program folder and remain available to other titles.

The pencil control edits the display name inline. Enter commits; Escape cancels; Insert while editing commits and closes the overlay.
