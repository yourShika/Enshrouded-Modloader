#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include "badge.h"

#include <algorithm>
#include <cmath>
#include <cstring>

#include "note_spv.h"
#include "output_color.h"

namespace EslNote
{
    namespace
    {
        using namespace EslVk;

        constexpr std::uint32_t kPushStages = VK_SHADER_STAGE_VERTEX_BIT | VK_SHADER_STAGE_FRAGMENT_BIT;
        struct Push { float rect[4]; float misc[4]; };

        // The colours of the ESL Loader window.
        constexpr float kPlate[3] = { 0.071f, 0.078f, 0.090f };
        constexpr float kPlateAlpha = 0.80f;
        constexpr float kBar[3] = { 0.941f, 0.565f, 0.329f };
        constexpr float kText[3] = { 0.949f, 0.945f, 0.929f };

        // Coverage of a pixel by a rectangle with round corners.
        float Round(float x, float y, float left, float top, float right, float bottom, float radius)
        {
            const float dx = (std::max)((std::max)(left + radius - x, x - (right - radius)), 0.0f);
            const float dy = (std::max)((std::max)(top + radius - y, y - (bottom - radius)), 0.0f);
            return std::clamp(radius - std::sqrt(dx * dx + dy * dy) + 0.5f, 0.0f, 1.0f);
        }

        // Everything of GDI in one place, freed in any case.
        struct Canvas
        {
            HDC dc = nullptr;
            HFONT font = nullptr;
            HBITMAP bitmap = nullptr;
            HGDIOBJ oldFont = nullptr, oldBitmap = nullptr;
            ~Canvas()
            {
                if (oldBitmap != nullptr) SelectObject(dc, oldBitmap);
                if (oldFont != nullptr) SelectObject(dc, oldFont);
                if (bitmap != nullptr) DeleteObject(bitmap);
                if (font != nullptr) DeleteObject(font);
                if (dc != nullptr) DeleteDC(dc);
            }
        };
    }

    std::uint32_t Margin(std::uint32_t imageHeight) { return (std::max)(8u, imageHeight * 24 / 1080); }

    Picture Paint(const std::wstring& text, std::uint32_t imageWidth, std::uint32_t imageHeight)
    {
        const float scale = std::clamp(static_cast<float>(imageHeight) / 1080.0f, 0.65f, 4.0f);
        const auto px = [&](float size) { return static_cast<int>(std::lround(size * scale)); };
        Canvas canvas;
        canvas.dc = CreateCompatibleDC(nullptr);
        // Grey edges, no coloured ones: the plate is transparent.
        canvas.font = CreateFontW(-px(19), 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_TT_PRECIS, CLIP_DEFAULT_PRECIS,
                                  ANTIALIASED_QUALITY, DEFAULT_PITCH | FF_SWISS, L"Segoe UI");
        if (canvas.dc == nullptr || canvas.font == nullptr)
            return {};
        canvas.oldFont = SelectObject(canvas.dc, canvas.font);
        SIZE size{};
        if (text.empty() || text.size() > 200 || !GetTextExtentPoint32W(canvas.dc, text.c_str(), static_cast<int>(text.size()), &size))
            return {};
        const int bar = (std::max)(2, px(4)), padX = px(14), padY = px(8), gap = px(11);
        const int width = padX + bar + gap + size.cx + padX, height = size.cy + 2 * padY;
        if (size.cx <= 0 || width + 2 * static_cast<int>(Margin(imageHeight)) > static_cast<int>(imageWidth) || height > static_cast<int>(imageHeight) / 4)
            return {};

        BITMAPINFO info{};
        info.bmiHeader.biSize = sizeof info.bmiHeader;
        info.bmiHeader.biWidth = width;
        info.bmiHeader.biHeight = -height;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        void* bits = nullptr;
        canvas.bitmap = CreateDIBSection(canvas.dc, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (canvas.bitmap == nullptr || bits == nullptr)
            return {};
        canvas.oldBitmap = SelectObject(canvas.dc, canvas.bitmap);
        std::memset(bits, 0, static_cast<std::size_t>(width) * height * 4);
        SetBkMode(canvas.dc, TRANSPARENT);
        SetTextColor(canvas.dc, RGB(255, 255, 255));
        TextOutW(canvas.dc, padX + bar + gap, padY, text.c_str(), static_cast<int>(text.size()));
        GdiFlush();

        Picture picture;
        picture.width = static_cast<std::uint32_t>(width);
        picture.height = static_cast<std::uint32_t>(height);
        picture.rgba.resize(static_cast<std::size_t>(width) * height * 4);
        const auto* glyphs = static_cast<const std::uint8_t*>(bits);
        for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
            {
                const std::size_t at = (static_cast<std::size_t>(y) * width + x) * 4;
                const float cx = static_cast<float>(x) + 0.5f, cy = static_cast<float>(y) + 0.5f;
                const float plate = kPlateAlpha * Round(cx, cy, 0, 0, static_cast<float>(width), static_cast<float>(height), 6.0f * scale);
                const float mark = Round(cx, cy, static_cast<float>(padX), static_cast<float>(padY) + 3.0f * scale, static_cast<float>(padX + bar),
                                         static_cast<float>(height - padY) - 3.0f * scale, 0.5f * static_cast<float>(bar));
                const float glyph = static_cast<float>(glyphs[at + 1]) / 255.0f;
                float color[4] = { kPlate[0] * plate, kPlate[1] * plate, kPlate[2] * plate, plate };
                const auto over = [&](const float (&c)[3], float a) {
                    for (int i = 0; i < 3; ++i)
                        color[i] = c[i] * a + color[i] * (1.0f - a);
                    color[3] = a + color[3] * (1.0f - a);
                };
                over(kBar, mark);
                over(kText, glyph);
                for (int i = 0; i < 4; ++i)
                    picture.rgba[at + i] = static_cast<std::uint8_t>(std::lround(std::clamp(color[i], 0.0f, 1.0f) * 255.0f));
            }
        return picture;
    }

    bool Badge::Fail(const char* reason)
    {
        Destroy();
        m_error = reason;
        return false;
    }

    // With the memory properties of the device the wanted types come first, else by trial.
    bool Badge::Allocate(const VkMemoryRequirements& requirements, bool hostVisible, void** memory, void** mapped)
    {
        const VkPhysicalDeviceMemoryProperties& known = m_target.memoryProperties;
        const bool have = known.memoryTypeCount != 0 && known.memoryTypeCount <= 32;
        const std::uint32_t want = hostVisible ? VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT : VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT;
        for (int pass = 0; pass < 2; ++pass)
            for (std::uint32_t i = 0; i < (have ? known.memoryTypeCount : 32u); ++i)
            {
                const std::uint32_t flags = have ? known.memoryTypes[i].propertyFlags : want;
                if (((flags & want) == want) != (pass == 0) || (requirements.memoryTypeBits >> i & 1u) == 0 ||
                    (hostVisible && (flags & VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT) == 0))
                    continue;
                VkMemoryAllocateInfo info{};
                info.allocationSize = requirements.size;
                info.memoryTypeIndex = i;
                void* candidate = nullptr;
                if (m_api.allocateMemory(m_target.device, &info, nullptr, &candidate) != VK_SUCCESS || candidate == nullptr)
                    continue;
                if (mapped != nullptr && (m_api.mapMemory(m_target.device, candidate, 0, VK_WHOLE_SIZE, 0, mapped) != VK_SUCCESS || *mapped == nullptr))
                {
                    m_api.freeMemory(m_target.device, candidate, nullptr);
                    continue;
                }
                *memory = candidate;
                return true;
            }
        return false;
    }

    bool Badge::Create(const DeviceApi& api, const TargetInfo& target, const std::wstring& text)
    {
        m_api = api;
        m_target = target;
        void* const device = target.device;
        const Picture picture = Paint(text, target.width, target.height);
        if (picture.rgba.empty())
            return Fail("the text cannot be painted");
        m_width = picture.width;
        m_height = picture.height;

        VkImageCreateInfo image{};
        image.extent.width = m_width;
        image.extent.height = m_height;
        VkMemoryRequirements requirements{};
        if (m_api.createImage(device, &image, nullptr, &m_image) != VK_SUCCESS)
            return Fail("vkCreateImage");
        m_api.getImageMemoryRequirements(device, m_image, &requirements);
        if (!Allocate(requirements, false, &m_imageMemory, nullptr) || m_api.bindImageMemory(device, m_image, m_imageMemory, 0) != VK_SUCCESS)
            return Fail("memory for the image");
        VkImageViewCreateInfo view{};
        view.image = m_image;
        view.format = VK_FORMAT_R8G8B8A8_UNORM;
        if (m_api.createImageView(device, &view, nullptr, &m_view) != VK_SUCCESS)
            return Fail("vkCreateImageView");

        VkBufferCreateInfo buffer{};
        buffer.size = picture.rgba.size();
        buffer.usage = VK_BUFFER_USAGE_TRANSFER_SRC_BIT;
        if (m_api.createBuffer(device, &buffer, nullptr, &m_staging) != VK_SUCCESS)
            return Fail("vkCreateBuffer");
        m_api.getBufferMemoryRequirements(device, m_staging, &requirements);
        void* mapped = nullptr;
        if (!Allocate(requirements, true, &m_stagingMemory, &mapped) || m_api.bindBufferMemory(device, m_staging, m_stagingMemory, 0) != VK_SUCCESS)
            return Fail("memory for the upload");
        std::memcpy(mapped, picture.rgba.data(), picture.rgba.size());
        VkMappedMemoryRange range{};
        range.memory = m_stagingMemory;
        const bool flushed = m_api.flushMappedMemoryRanges(device, 1, &range) == VK_SUCCESS;
        m_api.unmapMemory(device, m_stagingMemory);
        if (!flushed)
            return Fail("vkFlushMappedMemoryRanges");

        const VkSamplerCreateInfo sampler{};
        const VkDescriptorSetLayoutBinding binding{};
        VkDescriptorSetLayoutCreateInfo setLayout{};
        setLayout.bindingCount = 1;
        setLayout.pBindings = &binding;
        const VkDescriptorPoolSize poolSize{};
        VkDescriptorPoolCreateInfo pool{};
        pool.poolSizeCount = 1;
        pool.pPoolSizes = &poolSize;
        if (m_api.createSampler(device, &sampler, nullptr, &m_sampler) != VK_SUCCESS ||
            m_api.createDescriptorSetLayout(device, &setLayout, nullptr, &m_setLayout) != VK_SUCCESS ||
            m_api.createDescriptorPool(device, &pool, nullptr, &m_pool) != VK_SUCCESS)
            return Fail("sampler and descriptors");
        VkDescriptorSetAllocateInfo allocate{};
        allocate.descriptorPool = m_pool;
        allocate.descriptorSetCount = 1;
        allocate.pSetLayouts = &m_setLayout;
        if (m_api.allocateDescriptorSets(device, &allocate, &m_set) != VK_SUCCESS)
            return Fail("vkAllocateDescriptorSets");
        VkDescriptorImageInfo imageInfo{};
        imageInfo.sampler = m_sampler;
        imageInfo.imageView = m_view;
        VkWriteDescriptorSet write{};
        write.dstSet = m_set;
        write.descriptorCount = 1;
        write.pImageInfo = &imageInfo;
        m_api.updateDescriptorSets(device, 1, &write, 0, nullptr);

        VkShaderModuleCreateInfo shaders[2];
        shaders[0].codeSize = sizeof kNoteVertSpv;
        shaders[0].pCode = kNoteVertSpv;
        shaders[1].codeSize = sizeof kNoteFragSpv;
        shaders[1].pCode = kNoteFragSpv;
        for (int i = 0; i < 2; ++i)
            if (m_api.createShaderModule(device, &shaders[i], nullptr, &m_shaders[i]) != VK_SUCCESS)
                return Fail("vkCreateShaderModule");
        const VkPushConstantRange push{ kPushStages, 0, static_cast<std::uint32_t>(sizeof(Push)) };
        VkPipelineLayoutCreateInfo layout{};
        layout.setLayoutCount = 1;
        layout.pSetLayouts = &m_setLayout;
        layout.pushConstantRangeCount = 1;
        layout.pPushConstantRanges = &push;
        if (m_api.createPipelineLayout(device, &layout, nullptr, &m_layout) != VK_SUCCESS)
            return Fail("vkCreatePipelineLayout");

        const VkPipelineVertexInputStateCreateInfo vertexInput{};
        const VkPipelineInputAssemblyStateCreateInfo assembly{};
        VkPipelineViewportStateCreateInfo viewport{};
        viewport.viewportCount = viewport.scissorCount = 1;
        const VkPipelineRasterizationStateCreateInfo raster{};
        const VkPipelineMultisampleStateCreateInfo multisample{};
        VkPipelineColorBlendAttachmentState blend{};
        blend.blendEnable = 1;                             // premultiplied colour, the alpha of the image stays
        blend.srcColorBlendFactor = VK_BLEND_FACTOR_ONE;
        blend.dstColorBlendFactor = VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA;
        blend.colorBlendOp = VK_BLEND_OP_ADD;
        blend.srcAlphaBlendFactor = VK_BLEND_FACTOR_ZERO;
        blend.dstAlphaBlendFactor = VK_BLEND_FACTOR_ONE;
        blend.alphaBlendOp = VK_BLEND_OP_ADD;
        blend.colorWriteMask = VK_COLOR_COMPONENT_RGBA;
        VkPipelineColorBlendStateCreateInfo blending{};
        blending.attachmentCount = 1;
        blending.pAttachments = &blend;
        const std::uint32_t dynamic[2] = { VK_DYNAMIC_STATE_VIEWPORT, VK_DYNAMIC_STATE_SCISSOR };
        VkPipelineDynamicStateCreateInfo dynamicState{};
        dynamicState.dynamicStateCount = 2;
        dynamicState.pDynamicStates = dynamic;
        VkPipelineShaderStageCreateInfo stages[2];
        stages[0].stage = VK_SHADER_STAGE_VERTEX_BIT;
        stages[0].module = m_shaders[0];
        stages[1].stage = VK_SHADER_STAGE_FRAGMENT_BIT;
        stages[1].module = m_shaders[1];
        VkGraphicsPipelineCreateInfo pipeline{};
        pipeline.stageCount = 2;
        pipeline.pStages = stages;
        pipeline.pVertexInputState = &vertexInput;
        pipeline.pInputAssemblyState = &assembly;
        pipeline.pViewportState = &viewport;
        pipeline.pRasterizationState = &raster;
        pipeline.pMultisampleState = &multisample;
        pipeline.pColorBlendState = &blending;
        pipeline.pDynamicState = &dynamicState;
        pipeline.layout = m_layout;
        pipeline.renderPass = target.renderPass;
        if (m_api.createGraphicsPipelines(device, nullptr, 1, &pipeline, nullptr, &m_pipeline) != VK_SUCCESS)
            return Fail("vkCreateGraphicsPipelines");
        return true;
    }

    // Also after a half Create: every destroy function accepts a null handle.
    void Badge::Destroy()
    {
        void* const device = m_target.device;
        if (device == nullptr)
            return;
        m_api.destroyPipeline(device, m_pipeline, nullptr);
        for (void*& shader : m_shaders)
        {
            m_api.destroyShaderModule(device, shader, nullptr);
            shader = nullptr;
        }
        m_api.destroyPipelineLayout(device, m_layout, nullptr);
        m_api.destroyDescriptorPool(device, m_pool, nullptr);   // and its set
        m_api.destroyDescriptorSetLayout(device, m_setLayout, nullptr);
        m_api.destroySampler(device, m_sampler, nullptr);
        m_api.destroyImageView(device, m_view, nullptr);
        m_api.destroyImage(device, m_image, nullptr);
        m_api.freeMemory(device, m_imageMemory, nullptr);
        m_api.destroyBuffer(device, m_staging, nullptr);
        m_api.freeMemory(device, m_stagingMemory, nullptr);
        m_pipeline = m_layout = m_pool = m_set = m_setLayout = m_sampler = nullptr;
        m_view = m_image = m_imageMemory = m_staging = m_stagingMemory = nullptr;
        m_target.device = nullptr;
        m_uploaded = false;
    }

    void Badge::RecordUpload(void* commandBuffer)
    {
        if (m_uploaded)
            return;
        VkImageMemoryBarrier barrier{};
        barrier.image = m_image;
        barrier.newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        barrier.dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        m_api.cmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 0, nullptr, 1, &barrier);
        VkBufferImageCopy copy{};
        copy.imageExtent.width = m_width;
        copy.imageExtent.height = m_height;
        m_api.cmdCopyBufferToImage(commandBuffer, m_staging, m_image, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &copy);
        barrier.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        barrier.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        barrier.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
        m_api.cmdPipelineBarrier(commandBuffer, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 1, &barrier);
    }

    void Badge::RecordDraw(void* commandBuffer)
    {
        const float w = static_cast<float>(m_target.width), h = static_cast<float>(m_target.height);
        const std::uint32_t margin = Margin(m_target.height);
        VkViewport viewport{};
        viewport.width = w;
        viewport.height = h;
        VkRect2D scissor{};
        scissor.extent.width = m_target.width;
        scissor.extent.height = m_target.height;
        const bool srgb = m_target.colorFormat == VK_FORMAT_R8G8B8A8_SRGB || m_target.colorFormat == VK_FORMAT_B8G8R8A8_SRGB;
        Push push{};
        push.rect[0] = 2.0f * static_cast<float>(m_target.width - margin - m_width) / w - 1.0f;
        push.rect[1] = 2.0f * static_cast<float>(margin) / h - 1.0f;
        push.rect[2] = 2.0f * static_cast<float>(m_width) / w;
        push.rect[3] = 2.0f * static_cast<float>(m_height) / h;
        push.misc[0] = m_target.hdr10 ? EslColor::kHdrWhiteNits : srgb ? 1.0f : 0.0f;
        m_api.cmdSetViewport(commandBuffer, 0, 1, &viewport);
        m_api.cmdSetScissor(commandBuffer, 0, 1, &scissor);
        m_api.cmdBindPipeline(commandBuffer, VK_PIPELINE_BIND_POINT_GRAPHICS, m_pipeline);
        m_api.cmdBindDescriptorSets(commandBuffer, VK_PIPELINE_BIND_POINT_GRAPHICS, m_layout, 0, 1, &m_set, 0, nullptr);
        m_api.cmdPushConstants(commandBuffer, m_layout, kPushStages, 0, sizeof push, &push);
        m_api.cmdDraw(commandBuffer, 6, 1, 0, 0);
    }
}
