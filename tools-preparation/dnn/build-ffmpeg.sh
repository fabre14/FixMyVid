#!/usr/bin/env bash
set -euo pipefail

lab="$(realpath "${1:?Pass the path to the DNN build directory}")"
revision=664db42f0f111608bd61180d57c0de3116e3e8aa
patch_file="$(realpath "$(dirname "$0")/openvino-windows.patch")"
export PATH="$(cygpath -u "${FIXMYVID_DNN_TOOLCHAIN}")/mingw64/bin:$PATH"
openvino=../openvino_toolkit_windows_2026.5.0.23836.73088206582_x86_64/runtime

cd "$lab"
if [[ ! -d "FFmpeg-$revision" ]]; then
    tar -xf ffmpeg.tar.gz
    patch -d "FFmpeg-$revision" -p1 < "$patch_file"
fi

cd "FFmpeg-$revision"
if [[ "${2:-}" != "--resume" ]]; then
    ./configure --target-os=mingw32 --arch=x86_64 --cc=gcc --cxx=g++ \
        --disable-autodetect --disable-everything --disable-doc --disable-debug \
        --disable-ffplay --disable-ffprobe --disable-network --disable-x86asm \
        --enable-libonnxruntime --enable-libopenvino \
        --extra-cflags="-I../ort/build/native/include -I$openvino/include" \
        --extra-ldflags="-L../ort/runtimes/win-x64/native -L$openvino/lib/intel64/Release" \
        --enable-indev=lavfi --enable-protocol=file,pipe \
        --enable-demuxer=matroska,mov,avi,rawvideo --enable-muxer=matroska,null,rawvideo,framehash \
        --enable-decoder=wrapped_avframe,h264,hevc,mpeg4,rawvideo,ffv1 \
        --enable-encoder=wrapped_avframe,rawvideo,ffv1 \
        --enable-filter=dnn_processing,format,scale,testsrc,testsrc2
fi
mingw32-make -j8 ffmpeg.exe
