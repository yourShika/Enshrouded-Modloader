#pragma once

// The drawing part of esl_overlay.dll, called by layer.cpp. Rules:
//   - No note wanted: one atomic load, then the next present. The present thread never touches a file.
//   - A drawn frame waits on every semaphore of the present info and hands on exactly one of its own;
//     all other fields stay as they were. A frame that is not drawn goes on with the original info.
//   - Any Vulkan error or exception: the frame goes on unchanged, one log line, and nothing is drawn
//     until the game makes a new swapchain.
//   - When the note goes away, all objects are freed within the next frames. No present ever waits for the
//     GPU; only the end of a swapchain or a device does, for our own work.

#include <cstdint>

namespace EslNote
{
    // Calls nextPresent exactly once and returns its result.
    std::int32_t OnPresent(void* queue, std::uint32_t family, const void* presentInfo, void* nextPresent);
    void OnSwapchain(void* device, const void* createInfo, void* swapchain);
    void OnSwapchainImages(void* swapchain, const std::uint32_t* count, void* images);
    void OnSwapchainDestroyed(void* swapchain);    // right before vkDestroySwapchainKHR
    void OnDevice(void* device, const void* memoryProperties);
    void OnDeviceDestroyed(void* device);          // right before vkDestroyDevice
}
