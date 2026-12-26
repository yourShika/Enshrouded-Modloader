#pragma once

// The note itself: a dark plate with an orange bar and one line of text in the upper right corner. The
// picture is painted once with GDI for the height of the image, then drawn pixel by pixel.

#include <cstdint>
#include <string>
#include <vector>

#include "device_api.h"

namespace EslNote
{
    struct Picture
    {
        std::uint32_t width = 0, height = 0;
        std::vector<std::uint8_t> rgba;          // premultiplied, sRGB gamma space
    };

    // Without any Vulkan, for the test too. Empty when GDI fails or the text does not fit.
    Picture Paint(const std::wstring& text, std::uint32_t imageWidth, std::uint32_t imageHeight);
    std::uint32_t Margin(std::uint32_t imageHeight);

    class Badge
    {
    public:
        Badge() = default;
        Badge(const Badge&) = delete;
        Badge& operator=(const Badge&) = delete;

        bool Create(const DeviceApi& api, const TargetInfo& target, const std::wstring& text);
        void Destroy();                          // the caller guarantees that the GPU is done with it
        const std::string& Error() const { return m_error; }

        void RecordUpload(void* commandBuffer);  // outside a render pass; does nothing after the first submit
        void UploadSubmitted() { m_uploaded = true; }
        void RecordDraw(void* commandBuffer);    // inside the render pass

    private:
        bool Fail(const char* reason);
        bool Allocate(const EslVk::VkMemoryRequirements& requirements, bool hostVisible, void** memory, void** mapped);

        DeviceApi m_api;
        TargetInfo m_target;
        std::string m_error;
        std::uint32_t m_width = 0, m_height = 0;
        bool m_uploaded = false;

        void* m_image = nullptr;
        void* m_imageMemory = nullptr;
        void* m_view = nullptr;
        void* m_staging = nullptr;
        void* m_stagingMemory = nullptr;
        void* m_sampler = nullptr;
        void* m_setLayout = nullptr;
        void* m_pool = nullptr;
        void* m_set = nullptr;
        void* m_layout = nullptr;
        void* m_shaders[2] = {};
        void* m_pipeline = nullptr;
    };
}
