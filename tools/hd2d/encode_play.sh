#!/usr/bin/env bash
# Join two 24 fps Godot Movie Maker recordings, retaining in-game sound and the HUD.
set -euo pipefail
if [[ $# != 3 ]]; then
    echo "Usage: $0 town.avi battle.avi output.mp4" >&2
    exit 2
fi
# Skip six startup frames and omit the audio-drain frames at shutdown.
ffmpeg -hide_banner -loglevel error -i "$1" -i "$2" -filter_complex '
[0:v]trim=start_frame=6:end_frame=234,setpts=PTS-STARTPTS,fade=t=out:st=9.25:d=0.25[v0];
[0:a]atrim=start=0.25:end=9.75,asetpts=PTS-STARTPTS,afade=t=in:d=0.1,afade=t=out:st=9.25:d=0.25[a0];
[1:v]trim=start_frame=6:end_frame=578,setpts=PTS-STARTPTS,fade=t=in:d=0.16,fade=t=out:st=23.45:d=0.38[v1];
[1:a]atrim=start=0.25:end=24.083333,asetpts=PTS-STARTPTS,afade=t=in:d=0.16,afade=t=out:st=23.45:d=0.38[a1];
[v0][a0][v1][a1]concat=n=2:v=1:a=1[v][mix];[mix]volume=9dB,alimiter=limit=0.92:level=0:latency=1[a]' \
    -map '[v]' -map '[a]' -c:v libx264 -preset fast -crf 19 -r 24 -pix_fmt yuv420p \
    -c:a aac -b:a 192k -movflags +faststart -n "$3"
