#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <filesystem>
#include <vector>
#include <fcntl.h>
#include <io.h>

#include "gpu.h"
#include "rife.h"
#include "../frame-profile.h"

namespace {

FrameProfile profile;

bool write_frame(const void* pixels, std::size_t size)
{
    return std::fwrite(pixels, 1, size, stdout) == size;
}

int interpolate(int width, int height, const std::filesystem::path& models, int gpu)
{
    if (!std::filesystem::is_regular_file(models / L"flownet.param") ||
        !std::filesystem::is_regular_file(models / L"flownet.bin"))
    {
        std::fputs("RIFE 4.6 model files are missing.\n", stderr);
        return 2;
    }

    RIFE rife(gpu, false, false, false, 1, false, true);
    if (rife.load(models.wstring()) != 0)
    {
        std::fputs("Could not load RIFE 4.6.\n", stderr);
        return 3;
    }

    const auto bytes = static_cast<std::size_t>(width) * height * 3;
    std::vector<unsigned char> previous(bytes);
    std::vector<unsigned char> next(bytes);
    ncnn::Mat midpoint(width, height, std::size_t{3}, 3);
    bool has_previous = false;
    profile.ready();
    while (true)
    {
        // A byte before each BGR24 frame tells the worker whether to hold at a scene cut.
        const int flags = std::fgetc(stdin);
        if (flags == EOF)
        {
            if (std::ferror(stdin) || !has_previous) return 4;
            if (!write_frame(previous.data(), bytes) || !write_frame(previous.data(), bytes)) return 5;
            return std::fflush(stdout) == 0 ? 0 : 5;
        }
        if ((flags != 0 && flags != 1) || std::fread(next.data(), 1, bytes, stdin) != bytes)
        {
            std::fputs("Truncated or invalid RIFE input frame.\n", stderr);
            return 4;
        }

        if (has_previous)
        {
            if (!write_frame(previous.data(), bytes)) return 5;
            if (flags == 1)
            {
                if (!write_frame(previous.data(), bytes)) return 5;
            }
            else
            {
                ncnn::Mat first(width, height, previous.data(), std::size_t{3}, 3);
                ncnn::Mat second(width, height, next.data(), std::size_t{3}, 3);
                if (!profile.process([&] { return rife.process(first, second, 0.5f, midpoint) == 0 && !midpoint.empty(); }))
                {
                    std::fputs("RIFE frame interpolation failed.\n", stderr);
                    return 6;
                }
                if (!write_frame(midpoint.data, bytes)) return 5;
            }
        }
        previous.swap(next);
        has_previous = true;
    }
}

} // namespace

int wmain(int argc, wchar_t** argv)
{
    const bool probe = argc == 2 && std::wcscmp(argv[1], L"--probe") == 0;
    if (!probe && argc != 4) return 1;
    if (_setmode(_fileno(stdin), _O_BINARY) < 0 || _setmode(_fileno(stdout), _O_BINARY) < 0) return 1;
    const int width = probe ? 0 : _wtoi(argv[1]);
    const int height = probe ? 0 : _wtoi(argv[2]);
    if (!probe && (width < 2 || width > 1920 || height < 2 || height > 1080)) return 1;
    ncnn::create_gpu_instance();
    int status = 7;
    if (ncnn::get_gpu_count() > 0)
        status = probe ? 0 : interpolate(width, height, argv[3], ncnn::get_default_gpu_index());
    else
        std::fputs("RIFE needs a Vulkan GPU.\n", stderr);
    if (!probe && status == 0) profile.report();
    ncnn::destroy_gpu_instance();
    return status;
}
