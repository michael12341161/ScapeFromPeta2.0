Place every WebGL video in this folder.

Requirements for best Unity 2019 WebGL compatibility:
- MP4 container
- H.264 video codec
- AAC audio codec
- 1280x720 max resolution
- 30 fps target

The updated runtime scripts load videos from:
Application.streamingAssetsPath + "/Videos/<file>.mp4"

Hosted WebGL fallback:
- Unity Play / Struckd hosted builds now try to read the runtime
  streamingAssetsUrl from the WebGL page itself before falling back to any
  manual External Url.
- If Unity Play or another host fails to serve StreamingAssets correctly,
  put the MP4 on a CDN or normal web host and paste the direct HTTPS file URL
  into the script's External Url field in the Inspector.
- Unity Play specifically does not expose this project's
  /StreamingAssets/Videos/<file>.mp4 path as a public video URL, so the
  External Url field is the reliable fix for intro/jumpscare playback there.
- You can also set one global base folder for all videos by editing:
  Assets/Resources/WebGLVideoHostingSettings.json
  Example:
  { "externalBaseUrl": "https://cdn.example.com/finalgame/videos/" }
  Then Startmenu.mp4, girl.mp4, whitelady.mp4, etc. will all resolve from
  that folder automatically when no per-object External Url is set.
- The remote server should return:
  - Content-Type: video/mp4
  - Access-Control-Allow-Origin: *  (or your game host domain)
- Use a direct file URL, not a preview/share page.
- Example:
  https://cdn.example.com/finalgame/videos/Startmenu.mp4

If an older scene still has a VideoClip assigned, the scripts use the clip
name to infer the StreamingAssets file name. For example:
- VideoClip named "Startmenu" -> Videos/Startmenu.mp4

For the cleanest WebGL build, populate the new File Name / External Url
fields in the Inspector and then clear the old VideoClip reference so Unity
does not keep warning about embedded WebGL VideoClips.

Recommended manual VideoPlayer settings for any new scene object:
- Source: URL
- Play On Awake: Off
- Wait For First Frame: On
- Skip On Drop: Off
- Audio Output Mode: Direct for WebGL-hosted video audio
- Use Audio Source only for non-video fallback AudioClips or non-WebGL targets
