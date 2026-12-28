#!/bin/sh
# Makes the tests' OGGs, of nothing but tones: `sh make.sh`, with ffmpeg on the path. The WAVs are made as the tests run (TestSound).
make() { name=$1; shift; ffmpeg -v error -y -f lavfi -i "$1" -map_metadata -1 -fflags +bitexact -flags:a +bitexact -c:a libvorbis -q:a 6 $2 "$name.ogg"; }
cd "$(dirname "$0")" || exit 1
# A second, 440 Hz on the left and 660 on the right.
make sides "aevalsrc=0.5*sin(2*PI*440*t)|0.5*sin(2*PI*660*t):s=44100:d=1"
# 441 Hz, and 3000 once past sample 40,000, which its loop never comes to.
make loop "aevalsrc=0.5*sin(2*PI*if(lt(t\,40000/44100)\,441\,3000)*t):s=44100:d=1.133787" "-metadata LOOPSTART=10000 -metadata LOOPLENGTH=20000"
# Eight seconds rising from 200 Hz, too long to be held whole.
make sweep "aevalsrc=0.5*sin(2*PI*(200*t+50*t*t))|0.5*sin(2*PI*(200*t+50*t*t)):s=44100:d=8"
# What isn't Vorbis.
ffmpeg -v error -y -f lavfi -i "sine=440:d=0.2:r=48000" -map_metadata -1 -fflags +bitexact -c:a libopus opus.ogg
