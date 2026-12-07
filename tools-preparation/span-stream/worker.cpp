#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <filesystem>
#include <memory>
#include <vector>
#include <fcntl.h>
#include <io.h>
#include "gpu.h"
#include "net.h"
#include "../frame-profile.h"
#ifdef FIXMYVID_CUGAN
#include "realcugan.h"
#endif
#ifdef FIXMYVID_ESRGAN
#include "realesrgan.h"
#endif

namespace {

FrameProfile profile;

constexpr int tile_size = 256;
constexpr int border = 10;

int mirror(int index, int size)
{
    const int period = 2 * (size - 1);
    index = std::abs(index) % period;
    return std::min(index, period - index);
}

bool upscale(ncnn::Net& model, const std::vector<unsigned char>& input,
             std::vector<unsigned char>& output, int width, int height, int scale)
{
    for (int y = 0; y < height; y += tile_size)
    for (int x = 0; x < width; x += tile_size)
    {
        const int tw = std::min(tile_size, width - x);
        const int th = std::min(tile_size, height - y);
        ncnn::Mat tile(tw + border * 2, th + border * 2, 3);
        if (tile.empty()) return false;
        for (int row = 0; row < tile.h; ++row)
        {
            const auto* source = input.data() + mirror(y + row - border, height) * width * 3;
            float* red = tile.channel(0).row(row);
            float* green = tile.channel(1).row(row);
            float* blue = tile.channel(2).row(row);
            for (int col = 0; col < tile.w; ++col)
            {
                const auto* pixel = source + mirror(x + col - border, width) * 3;
                red[col] = pixel[2] * (1.f / 255);
                green[col] = pixel[1] * (1.f / 255);
                blue[col] = pixel[0] * (1.f / 255);
            }
        }
        auto inference = model.create_extractor();
        ncnn::Mat image;
        if (inference.input("data", tile) != 0 || inference.extract("output", image) != 0 ||
            image.w != tile.w * scale || image.h != tile.h * scale || image.c != 3 ||
            image.elempack != 1 || image.elemsize != sizeof(float)) return false;
        const auto pack = [](float value) {
            return static_cast<unsigned char>(std::clamp(value * 255.f + .5f, 0.f, 255.f));
        };
        for (int row = 0; row < th * scale; ++row)
        {
            auto* target = output.data() + ((y * scale + row) * width * scale + x * scale) * 3;
            const float* red = image.channel(0).row(row + border * scale);
            const float* green = image.channel(1).row(row + border * scale);
            const float* blue = image.channel(2).row(row + border * scale);
            for (int col = 0; col < tw * scale; ++col)
            {
                const int offset = col + border * scale;
                *target++ = pack(blue[offset]);
                *target++ = pack(green[offset]);
                *target++ = pack(red[offset]);
            }
        }
    }
    return true;
}

template<class ProcessFrame>
int stream_frames(int width, int height, int scale, ProcessFrame process)
{
    std::vector<unsigned char> input(static_cast<size_t>(width) * height * 3);
    std::vector<unsigned char> output(input.size() * scale * scale);
    profile.ready();
    while (true)
    {
        const auto count = std::fread(input.data(), 1, input.size(), stdin);
        if (count == 0 && std::feof(stdin)) return std::fflush(stdout) == 0 ? 0 : 5;
        if (count != input.size())
        {
            std::fputs("Incomplete upscaler input frame.\n", stderr);
            return 3;
        }
        if (!profile.process([&] { return process(input, output); }))
        {
            std::fputs("Frame inference failed.\n", stderr);
            return 4;
        }
        if (std::fwrite(output.data(), 1, output.size(), stdout) != output.size()) return 5;
    }
}

int run_span(int width, int height, int scale, const std::filesystem::path& stem)
{
    ncnn::Net model;
    model.opt.use_vulkan_compute = true;
    model.set_vulkan_device(ncnn::get_default_gpu_index());
    using File = std::unique_ptr<FILE, decltype(&std::fclose)>;
    const File param(_wfopen((stem.wstring() + L".param").c_str(), L"rb"), std::fclose);
    const File weights(_wfopen((stem.wstring() + L".bin").c_str(), L"rb"), std::fclose);
    if (!param || !weights || model.load_param(param.get()) || model.load_model(weights.get()))
    {
        std::fputs("Could not load the SPAN model.\n", stderr);
        return 2;
    }
    return stream_frames(width, height, scale, [&](const auto& input, auto& output) {
        return upscale(model, input, output, width, height, scale);
    });
}

#ifdef FIXMYVID_CUGAN
int run_cugan(int width, int height, int scale, const std::filesystem::path& stem, int noise)
{
    RealCUGAN model(ncnn::get_default_gpu_index());
    model.noise = noise;
    model.scale = scale;
    model.tilesize = tile_size;
    model.prepadding = scale == 2 ? 18 : scale == 3 ? 14 : 19;
    model.syncgap = 3;
    if (model.load(stem.wstring() + L".param", stem.wstring() + L".bin") != 0)
    {
        std::fputs("Could not load the Real-CUGAN model.\n", stderr);
        return 2;
    }
    return stream_frames(width, height, scale, [&](auto& input, auto& output) {
        const ncnn::Mat frame(width, height, input.data(), std::size_t{3}, 3);
        ncnn::Mat scaled(width * scale, height * scale, output.data(), std::size_t{3}, 3);
        return model.process(frame, scaled) == 0 && scaled.data == output.data();
    });
}
#endif

#ifdef FIXMYVID_ESRGAN
int run_esrgan(int width, int height, int scale, const std::filesystem::path& stem)
{
    RealESRGAN model(ncnn::get_default_gpu_index());
    model.scale = scale;
    model.tilesize = tile_size;
    model.prepadding = border;
    if (model.load(stem.wstring() + L".param", stem.wstring() + L".bin") != 0)
    {
        std::fputs("Could not load the Real-ESRGAN model.\n", stderr);
        return 2;
    }
    return stream_frames(width, height, scale, [&](auto& input, auto& output) {
        const ncnn::Mat frame(width, height, input.data(), std::size_t{3}, 3);
        ncnn::Mat scaled(width * scale, height * scale, output.data(), std::size_t{3}, 3);
        return model.process(frame, scaled) == 0 && scaled.data == output.data();
    });
}
#endif

} // namespace

int wmain(int argc, wchar_t** argv)
{
    bool probe = argc == 2 && std::wcscmp(argv[1], L"--probe") == 0;
    bool cugan = false;
    bool esrgan = false;
#ifdef FIXMYVID_CUGAN
    probe = probe || (argc == 2 && std::wcscmp(argv[1], L"--probe-cugan") == 0);
    cugan = argc == 6;
#endif
#ifdef FIXMYVID_ESRGAN
    probe = probe || (argc == 2 && std::wcscmp(argv[1], L"--probe-esrgan") == 0);
    esrgan = argc == 6 && std::wcscmp(argv[5], L"esrgan") == 0;
    if (esrgan) cugan = false;
#endif
    if (!probe && !cugan && !esrgan && argc != 5) return 1;
    const int width = probe ? 0 : _wtoi(argv[1]);
    const int height = probe ? 0 : _wtoi(argv[2]);
    const int scale = probe ? 0 : _wtoi(argv[3]);
    if (!probe && (width < 2 || width > 1920 || height < 2 || height > 1080 ||
        (scale != 2 && scale != 4 && !((cugan || esrgan) && scale == 3)))) return 1;
    if (_setmode(_fileno(stdin), _O_BINARY) < 0 || _setmode(_fileno(stdout), _O_BINARY) < 0) return 1;
    ncnn::create_gpu_instance();
    int result = 6;
    if (ncnn::get_gpu_count() > 0)
    {
        if (probe) result = 0;
#ifdef FIXMYVID_CUGAN
        else if (cugan) result = run_cugan(width, height, scale, argv[4], _wtoi(argv[5]));
#endif
#ifdef FIXMYVID_ESRGAN
        else if (esrgan) result = run_esrgan(width, height, scale, argv[4]);
#endif
        else result = run_span(width, height, scale, argv[4]);
    }
    if (!probe && result == 0) profile.report();
    ncnn::destroy_gpu_instance();
    return result;
}
