#pragma once

// What the overlay has to write into a swapchain.
// Origin: src/rework/output_color.h of Enshrouded Minimap Plus, commit 0c9796b (MIT), without the
// CPU colour math that only the map needs.

#include <cstdint>

#include "vk_min.h"

namespace EslColor
{
    enum class Output : std::uint8_t
    {
        Off,                              // unknown or unsupported: draw nothing
        Sdr,                              // sRGB values as they are
        SdrLinear,                        // linear values; the _SRGB format encodes them
        Hdr10,                            // BT.2020 primaries, ST 2084 (PQ)
    };

    constexpr bool IsHdr10Format(std::uint32_t format)
    {
        return format == EslVk::VK_FORMAT_A2B10G10R10_UNORM_PACK32 || format == EslVk::VK_FORMAT_A2R10G10B10_UNORM_PACK32;
    }

    // From vkCreateSwapchainKHR's create info. A format alone never means HDR: surfaces offer
    // the 10-bit formats with the sRGB color space too. sRGB values shown as PQ would be up to
    // 10,000 nits, so there is no guess.
    constexpr Output Classify(bool createInfoKnown, std::uint32_t format, std::uint32_t colorSpace)
    {
        if (!createInfoKnown)
            return Output::Off;
        if (colorSpace == EslVk::VK_COLOR_SPACE_HDR10_ST2084_EXT)
            return IsHdr10Format(format) ? Output::Hdr10 : Output::Off;
        if (colorSpace != EslVk::VK_COLOR_SPACE_SRGB_NONLINEAR_KHR)
            return Output::Off;
        switch (format)
        {
        case EslVk::VK_FORMAT_R8G8B8A8_UNORM:
        case EslVk::VK_FORMAT_B8G8R8A8_UNORM:
        case EslVk::VK_FORMAT_A8B8G8R8_UNORM_PACK32:
        case EslVk::VK_FORMAT_A2R10G10B10_UNORM_PACK32:
        case EslVk::VK_FORMAT_A2B10G10R10_UNORM_PACK32:
            return Output::Sdr;
        case EslVk::VK_FORMAT_R8G8B8A8_SRGB:
        case EslVk::VK_FORMAT_B8G8R8A8_SRGB:
            return Output::SdrLinear;
        default:
            return Output::Off;
        }
    }

    inline const char* OutputName(Output output)
    {
        switch (output)
        {
        case Output::Sdr: return "sdr";
        case Output::SdrLinear: return "sdr-linear";
        case Output::Hdr10: return "hdr10-pq";
        default: return "off";
        }
    }

    // Nits of sRGB white on HDR10. The game composites its own UI with 250 nits.
    constexpr float kHdrWhiteNits = 250.0f;
}
