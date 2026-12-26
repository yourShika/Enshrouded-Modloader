#pragma once

// The device-level Vulkan functions the note uses, resolved by name through
// vkGetDeviceProcAddr. After DeviceApi and LoadDeviceApi in src/rework/gpu_minimap.* of Enshrouded
// Minimap Plus, commit 0c9796b (MIT).

#include "vk_min.h"

// X(member, name): `member` calls vk<name>.
#define ESL_DEVICE_FUNCTIONS(X) \
    X(createBuffer, CreateBuffer) X(destroyBuffer, DestroyBuffer) \
    X(createImage, CreateImage) X(destroyImage, DestroyImage) \
    X(createImageView, CreateImageView) X(destroyImageView, DestroyImageView) \
    X(createSampler, CreateSampler) X(destroySampler, DestroySampler) \
    X(createShaderModule, CreateShaderModule) X(destroyShaderModule, DestroyShaderModule) \
    X(createDescriptorSetLayout, CreateDescriptorSetLayout) X(destroyDescriptorSetLayout, DestroyDescriptorSetLayout) \
    X(createDescriptorPool, CreateDescriptorPool) X(destroyDescriptorPool, DestroyDescriptorPool) \
    X(createPipelineLayout, CreatePipelineLayout) X(destroyPipelineLayout, DestroyPipelineLayout) \
    X(createGraphicsPipelines, CreateGraphicsPipelines) X(destroyPipeline, DestroyPipeline) \
    X(getBufferMemoryRequirements, GetBufferMemoryRequirements) X(getImageMemoryRequirements, GetImageMemoryRequirements) \
    X(allocateMemory, AllocateMemory) X(freeMemory, FreeMemory) \
    X(bindBufferMemory, BindBufferMemory) X(bindImageMemory, BindImageMemory) \
    X(mapMemory, MapMemory) X(unmapMemory, UnmapMemory) X(flushMappedMemoryRanges, FlushMappedMemoryRanges) \
    X(allocateDescriptorSets, AllocateDescriptorSets) X(updateDescriptorSets, UpdateDescriptorSets) \
    X(createRenderPass, CreateRenderPass) X(destroyRenderPass, DestroyRenderPass) \
    X(createFramebuffer, CreateFramebuffer) X(destroyFramebuffer, DestroyFramebuffer) \
    X(createCommandPool, CreateCommandPool) X(destroyCommandPool, DestroyCommandPool) \
    X(allocateCommandBuffers, AllocateCommandBuffers) \
    X(beginCommandBuffer, BeginCommandBuffer) X(endCommandBuffer, EndCommandBuffer) \
    X(cmdPipelineBarrier, CmdPipelineBarrier) X(cmdCopyBufferToImage, CmdCopyBufferToImage) \
    X(cmdBeginRenderPass, CmdBeginRenderPass) X(cmdEndRenderPass, CmdEndRenderPass) \
    X(cmdBindPipeline, CmdBindPipeline) X(cmdBindDescriptorSets, CmdBindDescriptorSets) \
    X(cmdPushConstants, CmdPushConstants) X(cmdDraw, CmdDraw) \
    X(cmdSetViewport, CmdSetViewport) X(cmdSetScissor, CmdSetScissor) \
    X(createSemaphore, CreateSemaphore) X(destroySemaphore, DestroySemaphore) \
    X(createFence, CreateFence) X(destroyFence, DestroyFence) \
    X(getFenceStatus, GetFenceStatus) X(resetFences, ResetFences) X(waitForFences, WaitForFences) \
    X(queueSubmit, QueueSubmit) X(queueWaitIdle, QueueWaitIdle) \
    X(getSwapchainImages, GetSwapchainImagesKHR)

namespace EslNote
{
    struct DeviceApi
    {
#define X(member, name) EslVk::PFN_##name member = nullptr;
        ESL_DEVICE_FUNCTIONS(X)
#undef X
    };

    // False when a function is missing; `missing` then names the first one.
    inline bool LoadDeviceApi(DeviceApi& api, void* device, EslVk::PFN_GetDeviceProcAddr getDeviceProcAddr, const char** missing)
    {
#define X(member, name) \
        api.member = reinterpret_cast<EslVk::PFN_##name>(getDeviceProcAddr(device, "vk" #name)); \
        if (api.member == nullptr) { *missing = "vk" #name; return false; }
        ESL_DEVICE_FUNCTIONS(X)
#undef X
        return true;
    }

    struct TargetInfo
    {
        void* device = nullptr;
        void* renderPass = nullptr;           // 1 colour attachment, LOAD/STORE, PRESENT_SRC in and out
        std::uint32_t colorFormat = 0;        // swapchain format
        bool hdr10 = false;                   // BT.2020 PQ swapchain; needs a 10-bit colorFormat
        std::uint32_t width = 0, height = 0;
        std::uint32_t frameSlots = 0;         // command buffer + fence pairs of the host
        // From the layer. Without it (memoryTypeCount 0) the memory types are tried in order.
        EslVk::VkPhysicalDeviceMemoryProperties memoryProperties;
    };
}
