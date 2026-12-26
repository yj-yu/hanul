#!/usr/bin/env bash
# Retain captured timing, sounds and UI. Drop only the first six frames and the closing audio-drain frames.
set -euo pipefail
if [[ $# != 2 ]]; then
    echo "Usage: $0 maenaru.avi output.mp4" >&2
    exit 2
fi
IFS=, read -r rate frames < <(ffprobe -v error -select_streams v:0 -show_entries stream=r_frame_rate,nb_frames -of csv=p=0 "$1")
if [[ ! $rate =~ ^(12|24)/1$ || ! $frames =~ ^[0-9]+$ || $frames -le 30 ]]; then
    echo "Expected a finished 12 or 24 fps Godot Movie Maker capture." >&2
    exit 1
fi
end=$((frames - 13))
read -r start_seconds end_seconds fade < <(LC_ALL=C awk -v rate="${rate%/*}" -v end="$end" \
    'BEGIN { printf "%.8f %.8f %.8f\n", 6/rate, end/rate, (end-6)/rate-0.42 }')
ffmpeg -v error -n -i "$1" \
    -vf "trim=start_frame=6:end_frame=$end,setpts=PTS-STARTPTS,fade=t=in:d=0.15,fade=t=out:st=$fade:d=0.4" \
    -af "atrim=start=$start_seconds:end=$end_seconds,asetpts=PTS-STARTPTS,volume=6dB,alimiter=limit=0.92:level=0:latency=1,afade=t=in:d=0.1,afade=t=out:st=$fade:d=0.4" \
    -c:v libx264 -threads 3 -preset fast -crf 18 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart "$2"
