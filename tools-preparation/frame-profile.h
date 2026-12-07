#pragma once

#include <chrono>
#include <cstdio>
#include <cstdlib>

struct FrameProfile
{
    using Clock = std::chrono::steady_clock;
    const bool enabled = std::getenv("FIXMYVID_PROFILE_NATIVE") != nullptr;
    const Clock::time_point start = Clock::now();
    Clock::duration load{};
    Clock::duration inference{};
    unsigned long long frames = 0;

    void ready()
    {
        if (enabled) load = Clock::now() - start;
    }

    template<class Infer>
    bool process(Infer infer)
    {
        if (!enabled) return infer();
        const auto began = Clock::now();
        const bool ok = infer();
        inference += Clock::now() - began;
        if (ok) ++frames;
        return ok;
    }

    void report() const
    {
        if (!enabled) return;
        using Us = std::chrono::microseconds;
        std::fprintf(stderr, "FIXMYVID_PROFILE %lld %lld %llu\n",
            static_cast<long long>(std::chrono::duration_cast<Us>(load).count()),
            static_cast<long long>(std::chrono::duration_cast<Us>(inference).count()), frames);
    }
};
