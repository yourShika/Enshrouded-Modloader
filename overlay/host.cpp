// Draws the note into the game's swapchain image, right before the present.
//
// Origin: src/overlay/overlay_host.cpp of Enshrouded Loot Magnet 2.0.0: the same records, frame
// slots with fences and one semaphore per image. The menu is replaced by one picture (badge.cpp).

#include "host.h"

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <algorithm>
#include <atomic>
#include <cstring>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

#include "badge.h"
#include "device_api.h"
#include "output_color.h"
#include "overlay_api.h"

namespace EslNote
{
    // Thrown by Require, caught in DrawCatching together with every other exception. Its name is in the DLL. In the namespace without a name it would carry a hash of the build folder.
    struct Failure { const char* what; std::int32_t result; };

    namespace
    {
        using namespace EslVk;

        constexpr std::uint32_t kMaxWaitSemaphores = 8;
        constexpr std::uint32_t kMaxImages = 14;            // far more than any game uses
        constexpr std::uint32_t kMinFrameSlots = 4;
        constexpr std::uint32_t kUnknownFamily = ~0u;       // the layer never saw this queue
        constexpr std::uint64_t kIdleTimeoutNs = 1000000000ull;

        // ---------------------------------------------------------------- what the layer reported

        struct Swapchain
        {
            void* handle = nullptr;
            void* device = nullptr;
            std::uint32_t generation = 0;                   // new with every creation, also on a reused handle
            EslColor::Output output = EslColor::Output::Off;
            std::uint32_t format = 0, width = 0, height = 0;
            std::vector<void*> images;                      // empty: ask Vulkan
        };

        std::mutex g_recordMutex;                           // the records and the pending log lines
        std::vector<Swapchain> g_swapchains;                // newest last
        std::uint32_t g_generation = 0;
        std::uint32_t g_failedGeneration = 0;               // nothing is drawn while this is the newest one
        struct Device
        {
            void* handle = nullptr;
            std::uint32_t epoch = 0;                        // ++ with every report: a new device can get the handle of a dead one
            VkPhysicalDeviceMemoryProperties memoryProperties;
        };
        std::vector<Device> g_devices;                      // until OnDeviceDestroyed
        std::vector<std::string> g_pendingLog;
        std::wstring g_text;                                // what the core wants to show
        std::uint32_t g_textVersion = 0;                    // ++ with every new text

        std::atomic<bool> g_visible{ false };
        std::atomic<bool> g_haveObjects{ false };           // g_renderers or g_retired is not empty
        std::uint32_t g_reported = 0;                       // text version whose first frame is in the log
        std::uint32_t g_reportedOff = 0;                    // swapchain whose unknown format is in the log

        void RememberSwapchain(void* device, const VkSwapchainCreateInfoKHR& info, void* handle)
        {
            Swapchain record;
            record.handle = handle;
            record.device = device;
            record.output = (info.imageUsage & VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT) != 0
                ? EslColor::Classify(true, info.imageFormat, info.imageColorSpace) : EslColor::Output::Off;
            record.format = info.imageFormat;
            record.width = info.imageExtent.width;
            record.height = info.imageExtent.height;

            std::lock_guard<std::mutex> lock(g_recordMutex);
            record.generation = ++g_generation;
            g_swapchains.erase(std::remove_if(g_swapchains.begin(), g_swapchains.end(), [&](const Swapchain& known) {
                return known.handle == handle || known.handle == info.oldSwapchain;
            }), g_swapchains.end());
            g_swapchains.push_back(std::move(record));
        }

        void RememberImages(void* handle, const std::uint32_t* count, void* const* images)
        {
            if (count == nullptr || images == nullptr || *count == 0 || *count > kMaxImages)
                return;
            std::lock_guard<std::mutex> lock(g_recordMutex);
            for (Swapchain& known : g_swapchains)
                if (known.handle == handle)
                    known.images.assign(images, images + *count);
        }

        bool FindSwapchain(void* handle, Swapchain& out)
        {
            std::lock_guard<std::mutex> lock(g_recordMutex);
            for (const Swapchain& known : g_swapchains)
                if (known.handle == handle)
                {
                    out = known;
                    return true;
                }
            return false;
        }

        void RememberDevice(void* handle, const VkPhysicalDeviceMemoryProperties& memoryProperties)
        {
            std::lock_guard<std::mutex> lock(g_recordMutex);
            auto known = std::find_if(g_devices.begin(), g_devices.end(), [&](const Device& device) { return device.handle == handle; });
            if (known == g_devices.end())
                known = g_devices.insert(known, Device{ handle, 0, {} });
            ++known->epoch;
            known->memoryProperties = memoryProperties;
        }

        // Epoch 0 and no memory properties for a device the layer did not report.
        Device FindDevice(void* handle)
        {
            std::lock_guard<std::mutex> lock(g_recordMutex);
            for (const Device& known : g_devices)
                if (known.handle == handle)
                    return known;
            Device unknown;
            unknown.handle = handle;
            return unknown;
        }

        // ---------------------------------------------------------------- renderer (present thread)

        struct Renderer
        {
            DeviceApi api;
            void* device = nullptr;
            void* swapchain = nullptr;
            void* queue = nullptr;
            std::uint32_t family = 0, generation = 0, deviceEpoch = 0;
            std::vector<void*> images, views, framebuffers, signalSemaphores;    // one per swapchain image
            void* commandPool = nullptr;
            void* renderPass = nullptr;
            struct Slot { void* commandBuffer = nullptr; void* fence = nullptr; bool submitted = false; };
            std::vector<Slot> slots;                        // used strictly in turn: the next one is the oldest
            std::size_t nextSlot = 0;
            Badge badge;
            std::uint32_t textVersion = 0;
            std::uint32_t width = 0, height = 0;
            bool failed = false;                            // a call on it failed: build a new one
            std::size_t presentsLeft = 0;                   // once retired: see Tidy
        };

        std::mutex g_renderMutex;
        std::vector<std::unique_ptr<Renderer>> g_renderers; // at most one per device
        std::vector<std::unique_ptr<Renderer>> g_retired;   // not used any more, but maybe still by the GPU

        void Require(std::int32_t result, const char* what)
        {
            if (result != VK_SUCCESS)
                throw Failure{ what, result };
        }

        void DestroyObjects(Renderer& r)
        {
            r.badge.Destroy();
            for (const Renderer::Slot& slot : r.slots)
                if (slot.fence != nullptr)
                    r.api.destroyFence(r.device, slot.fence, nullptr);
            for (void* semaphore : r.signalSemaphores)
                r.api.destroySemaphore(r.device, semaphore, nullptr);
            for (void* framebuffer : r.framebuffers)
                r.api.destroyFramebuffer(r.device, framebuffer, nullptr);
            for (void* view : r.views)
                r.api.destroyImageView(r.device, view, nullptr);
            if (r.renderPass != nullptr)
                r.api.destroyRenderPass(r.device, r.renderPass, nullptr);
            if (r.commandPool != nullptr)
                r.api.destroyCommandPool(r.device, r.commandPool, nullptr);
        }

        std::vector<std::unique_ptr<Renderer>>::iterator RendererOf(void* device)
        {
            return std::find_if(g_renderers.begin(), g_renderers.end(), [&](const auto& renderer) { return renderer->device == device; });
        }

        void Count() { g_haveObjects = !g_renderers.empty() || !g_retired.empty(); }

        // Takes the renderer out of use. Nothing waits here: this runs inside the game's present, and the
        // game may have work in the queue that goes on only after this present.
        void Retire(std::vector<std::unique_ptr<Renderer>>::iterator renderer)
        {
            g_retired.reserve(g_retired.size() + 1);
            (*renderer)->presentsLeft = (*renderer)->images.size() + 2;
            g_retired.push_back(std::move(*renderer));
            g_renderers.erase(renderer);
        }

        // Once per present. Frees what the GPU is done with: our fences say so for our own work. A present
        // that waits on one of our semaphores has no fence, so every image has to come round once more.
        void Tidy()
        {
            for (std::size_t i = g_retired.size(); i-- > 0;)
            {
                Renderer& r = *g_retired[i];
                std::int32_t status = VK_SUCCESS;
                for (const Renderer::Slot& slot : r.slots)
                    if (slot.submitted && status == VK_SUCCESS)
                        status = r.api.getFenceStatus(r.device, slot.fence);
                if (status == VK_NOT_READY || (status == VK_SUCCESS && r.presentsLeft-- != 0))
                    continue;
                if (status == VK_SUCCESS)
                    DestroyObjects(r);
                g_retired.erase(g_retired.begin() + static_cast<std::ptrdiff_t>(i));   // after an error the objects are left alone
            }
            Count();
            if (!g_haveObjects && !g_visible)
            {
                std::lock_guard<std::mutex> records(g_recordMutex);
                g_pendingLog.push_back("everything on the GPU is freed");
            }
        }

        bool WaitForOurWork(const Renderer& r)
        {
            std::vector<void*> fences;
            for (const Renderer::Slot& slot : r.slots)
                if (slot.submitted)
                    fences.push_back(slot.fence);
            return fences.empty() ||
                r.api.waitForFences(r.device, static_cast<std::uint32_t>(fences.size()), fences.data(), 1, kIdleTimeoutNs) == VK_SUCCESS;
        }

        // The game destroys this swapchain right after this. It knows only its own work on the images.
        void ForgetSwapchain(void* handle)
        {
            {
                std::lock_guard<std::mutex> lock(g_renderMutex);
                for (const auto& renderer : g_retired)
                    if (renderer->swapchain == handle)
                        WaitForOurWork(*renderer);
                for (std::size_t i = g_renderers.size(); i-- > 0;)
                    if (g_renderers[i]->swapchain == handle)
                    {
                        WaitForOurWork(*g_renderers[i]);
                        Retire(g_renderers.begin() + static_cast<std::ptrdiff_t>(i));
                    }
            }
            std::lock_guard<std::mutex> lock(g_recordMutex);
            g_swapchains.erase(std::remove_if(g_swapchains.begin(), g_swapchains.end(),
                [&](const Swapchain& known) { return known.handle == handle; }), g_swapchains.end());
        }

        // The game destroys the device right after this. Everything of ours on it goes first, then the
        // records: the driver may give the handles to new objects. No other thread may use the device or
        // its queues now, so waiting for a queue is fine here.
        void ForgetDevice(void* handle)
        {
            {
                std::lock_guard<std::mutex> lock(g_renderMutex);
                const std::uint32_t epoch = FindDevice(handle).epoch;
                for (auto* list : { &g_renderers, &g_retired })
                    for (std::size_t i = list->size(); i-- > 0;)
                    {
                        Renderer& r = *(*list)[i];
                        if (r.device != handle)
                            continue;
                        // Else the objects are left alone.
                        if (r.deviceEpoch == epoch && WaitForOurWork(r) && r.api.queueWaitIdle(r.queue) == VK_SUCCESS)
                            DestroyObjects(r);
                        list->erase(list->begin() + static_cast<std::ptrdiff_t>(i));
                    }
                Count();
            }
            std::lock_guard<std::mutex> lock(g_recordMutex);
            g_swapchains.erase(std::remove_if(g_swapchains.begin(), g_swapchains.end(),
                [&](const Swapchain& known) { return known.device == handle; }), g_swapchains.end());
            g_devices.erase(std::remove_if(g_devices.begin(), g_devices.end(),
                [&](const Device& known) { return known.handle == handle; }), g_devices.end());
        }

        void* CreateRenderPass(const Renderer& r, std::uint32_t format)
        {
            VkAttachmentDescription color{};                // LOAD, STORE, PRESENT_SRC in and out
            color.format = format;
            VkAttachmentReference reference{};
            VkSubpassDescription subpass{};
            subpass.colorAttachmentCount = 1;
            subpass.pColorAttachments = &reference;
            VkRenderPassCreateInfo info{};
            info.attachmentCount = 1;
            info.pAttachments = &color;
            info.subpassCount = 1;
            info.pSubpasses = &subpass;
            // The change of the layout waits for the semaphore of the game too, not only the drawing.
            VkSubpassDependency dependency{};
            info.dependencyCount = 1;
            info.pDependencies = &dependency;
            void* renderPass = nullptr;
            Require(r.api.createRenderPass(r.device, &info, nullptr, &renderPass), "vkCreateRenderPass");
            return renderPass;
        }

        void CreateObjects(Renderer& r, const Swapchain& target, const Device& device, const std::wstring& text)
        {
            if (target.images.empty())
            {
                std::uint32_t count = 0;
                Require(r.api.getSwapchainImages(r.device, r.swapchain, &count, nullptr), "vkGetSwapchainImagesKHR");
                if (count == 0 || count > kMaxImages)
                    throw Failure{ "number of swapchain images", static_cast<std::int32_t>(count) };
                r.images.resize(count);
                Require(r.api.getSwapchainImages(r.device, r.swapchain, &count, r.images.data()), "vkGetSwapchainImagesKHR");
            }
            else
                r.images = target.images;

            VkCommandPoolCreateInfo poolInfo{};
            poolInfo.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
            poolInfo.queueFamilyIndex = r.family;
            Require(r.api.createCommandPool(r.device, &poolInfo, nullptr, &r.commandPool), "vkCreateCommandPool");
            r.renderPass = CreateRenderPass(r, target.format);

            for (void* image : r.images)
            {
                VkImageViewCreateInfo viewInfo{};
                viewInfo.image = image;
                viewInfo.format = target.format;
                void* view = nullptr;
                Require(r.api.createImageView(r.device, &viewInfo, nullptr, &view), "vkCreateImageView");
                r.views.push_back(view);

                VkFramebufferCreateInfo framebufferInfo{};
                framebufferInfo.renderPass = r.renderPass;
                framebufferInfo.attachmentCount = 1;
                framebufferInfo.pAttachments = &view;
                framebufferInfo.width = r.width;
                framebufferInfo.height = r.height;
                framebufferInfo.layers = 1;
                void* framebuffer = nullptr;
                Require(r.api.createFramebuffer(r.device, &framebufferInfo, nullptr, &framebuffer), "vkCreateFramebuffer");
                r.framebuffers.push_back(framebuffer);

                // Per image: an image is presented again only after it was acquired again, so the
                // earlier present has consumed this semaphore before it is signaled the next time.
                const VkSemaphoreCreateInfo semaphoreInfo{};
                void* semaphore = nullptr;
                Require(r.api.createSemaphore(r.device, &semaphoreInfo, nullptr, &semaphore), "vkCreateSemaphore");
                r.signalSemaphores.push_back(semaphore);
            }

            // Two more slots than images: at most that many of our submits can wait, then a frame is skipped.
            r.slots.resize((std::max)(kMinFrameSlots, static_cast<std::uint32_t>(r.images.size()) + 2));
            std::vector<void*> commandBuffers(r.slots.size());
            VkCommandBufferAllocateInfo allocateInfo{};
            allocateInfo.commandPool = r.commandPool;
            allocateInfo.commandBufferCount = static_cast<std::uint32_t>(commandBuffers.size());
            Require(r.api.allocateCommandBuffers(r.device, &allocateInfo, commandBuffers.data()), "vkAllocateCommandBuffers");
            for (std::size_t i = 0; i < r.slots.size(); ++i)
            {
                r.slots[i].commandBuffer = commandBuffers[i];
                VkFenceCreateInfo fenceInfo{};
                fenceInfo.flags = VK_FENCE_CREATE_SIGNALED_BIT;
                Require(r.api.createFence(r.device, &fenceInfo, nullptr, &r.slots[i].fence), "vkCreateFence");
            }

            TargetInfo info;
            info.device = r.device;
            info.renderPass = r.renderPass;
            info.colorFormat = target.format;
            info.hdr10 = target.output == EslColor::Output::Hdr10;
            info.width = r.width;
            info.height = r.height;
            info.frameSlots = static_cast<std::uint32_t>(r.slots.size());
            info.memoryProperties = device.memoryProperties;
            if (!r.badge.Create(r.api, info, text))
                throw std::string(r.badge.Error());
        }

        Renderer& Build(const Swapchain& target, void* queue, std::uint32_t family, const std::wstring& text, std::uint32_t textVersion)
        {
            const Device device = FindDevice(target.device);
            const auto old = RendererOf(target.device);
            if (old != g_renderers.end())
                Retire(old);
            g_renderers.reserve(g_renderers.size() + 1);    // nothing may throw once the objects exist
            // The game presents, so the Vulkan loader is there. Its functions run through every layer.
            const HMODULE loader = GetModuleHandleW(L"vulkan-1.dll");
            const auto getDeviceProcAddr = loader != nullptr
                ? reinterpret_cast<PFN_GetDeviceProcAddr>(GetProcAddress(loader, "vkGetDeviceProcAddr")) : nullptr;
            if (getDeviceProcAddr == nullptr)
                throw Failure{ "vkGetDeviceProcAddr is missing", 0 };

            auto renderer = std::make_unique<Renderer>();
            const char* missing = nullptr;
            if (!LoadDeviceApi(renderer->api, target.device, getDeviceProcAddr, &missing))
                throw Failure{ missing, 0 };
            renderer->device = target.device;
            renderer->swapchain = target.handle;
            renderer->queue = queue;
            renderer->family = family;
            renderer->generation = target.generation;
            renderer->deviceEpoch = device.epoch;
            renderer->width = target.width;
            renderer->height = target.height;
            renderer->textVersion = textVersion;
            try { CreateObjects(*renderer, target, device, text); }
            catch (...)
            {
                DestroyObjects(*renderer);                  // nothing of it reached a queue yet
                throw;
            }
            g_renderers.push_back(std::move(renderer));
            g_haveObjects = true;
            return *g_renderers.back();
        }

        void Record(Renderer& r, void* cmd, std::uint32_t imageIndex)
        {
            VkCommandBufferBeginInfo beginInfo{};
            beginInfo.flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
            Require(r.api.beginCommandBuffer(cmd, &beginInfo), "vkBeginCommandBuffer");
            r.badge.RecordUpload(cmd);
            VkRenderPassBeginInfo passInfo{};
            passInfo.renderPass = r.renderPass;
            passInfo.framebuffer = r.framebuffers[imageIndex];
            passInfo.renderArea.extent.width = r.width;
            passInfo.renderArea.extent.height = r.height;
            r.api.cmdBeginRenderPass(cmd, &passInfo, 0);
            r.badge.RecordDraw(cmd);
            r.api.cmdEndRenderPass(cmd);
            Require(r.api.endCommandBuffer(cmd), "vkEndCommandBuffer");
        }

        // True: submitted, and `semaphore` is the one the present has to wait on.
        bool Draw(void* queue, std::uint32_t family, const VkPresentInfoKHR& present, void*& semaphore)
        {
            if (present.waitSemaphoreCount > kMaxWaitSemaphores || present.swapchainCount != 1 || family == kUnknownFamily)
                return false;

            std::lock_guard<std::mutex> lock(g_renderMutex);
            if (!g_visible)
                return false;                               // the world started while this present waited
            std::wstring text;
            std::uint32_t textVersion = 0;
            {
                std::lock_guard<std::mutex> records(g_recordMutex);
                if (g_failedGeneration == g_generation)
                    return false;
                text = g_text;
                textVersion = g_textVersion;
            }
            Swapchain target;
            if (!FindSwapchain(present.pSwapchains[0], target))
                return false;
            if (target.output == EslColor::Output::Off)
            {
                if (g_reportedOff != target.generation)
                {
                    g_reportedOff = target.generation;
                    std::lock_guard<std::mutex> records(g_recordMutex);
                    g_pendingLog.push_back("not drawn: unknown picture format " + std::to_string(target.format));
                }
                return false;
            }
            const auto fits = [&](const Renderer& r) {
                return !r.failed && r.swapchain == target.handle && r.generation == target.generation && r.queue == queue && r.family == family && r.textVersion == textVersion &&
                    (target.images.empty() || r.images == target.images);
            };
            const auto existing = RendererOf(target.device);
            Renderer& r = existing != g_renderers.end() && fits(**existing) ? **existing : Build(target, queue, family, text, textVersion);
            const std::uint32_t imageIndex = present.pImageIndices[0];
            if (imageIndex >= r.images.size())
                throw Failure{ "image index", static_cast<std::int32_t>(imageIndex) };
            Renderer::Slot& slot = r.slots[r.nextSlot];
            const std::int32_t status = r.api.getFenceStatus(r.device, slot.fence);
            if (status == VK_NOT_READY)
                return false;                               // the GPU is behind: skip this frame
            Require(status, "vkGetFenceStatus");
            slot.submitted = false;

            Record(r, slot.commandBuffer, imageIndex);
            Require(r.api.resetFences(r.device, 1, &slot.fence), "vkResetFences");

            std::uint32_t waitStages[kMaxWaitSemaphores];
            std::fill(std::begin(waitStages), std::end(waitStages), VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT);
            void* const commandBuffer = slot.commandBuffer;
            void* const signal = r.signalSemaphores[imageIndex];
            VkSubmitInfo submit{};
            submit.waitSemaphoreCount = present.waitSemaphoreCount;
            submit.pWaitSemaphores = present.pWaitSemaphores;
            submit.pWaitDstStageMask = waitStages;
            submit.commandBufferCount = 1;
            submit.pCommandBuffers = &commandBuffer;
            submit.signalSemaphoreCount = 1;
            submit.pSignalSemaphores = &signal;
            Require(r.api.queueSubmit(queue, 1, &submit, slot.fence), "vkQueueSubmit");
            slot.submitted = true;
            r.badge.UploadSubmitted();
            r.nextSlot = (r.nextSlot + 1) % r.slots.size();
            semaphore = signal;                             // from here on the present has to wait on it, whatever happens
            if (g_reported != textVersion)
            {
                g_reported = textVersion;
                try
                {
                    std::lock_guard<std::mutex> records(g_recordMutex);
                    g_pendingLog.push_back("drawn, " + std::to_string(r.width) + " x " + std::to_string(r.height) + ", " + EslColor::OutputName(target.output));
                }
                catch (...) {}
            }
            return true;
        }

        void SwitchOff(const std::string& reason)
        {
            {
                std::lock_guard<std::mutex> lock(g_renderMutex);
                for (const auto& renderer : g_renderers)
                    renderer->failed = true;
            }
            std::lock_guard<std::mutex> lock(g_recordMutex);
            g_failedGeneration = g_generation;
            g_pendingLog.push_back("off until the next swapchain: " + reason);
        }

        // Before every present while there are objects. In a world that is only until they are freed.
        void CleanUp()
        {
            try
            {
                std::lock_guard<std::mutex> lock(g_renderMutex);
                while (!g_visible && !g_renderers.empty())
                    Retire(g_renderers.end() - 1);
                Tidy();
            }
            catch (...) {}
        }

        // Nothing may leave this function: the game's present has to go on. Access violations of a
        // driver land in catch (...) too, because esl_overlay.dll is built with /EHa.
        bool DrawCatching(void* queue, std::uint32_t family, const VkPresentInfoKHR& present, void*& semaphore)
        {
            try
            {
                try { return Draw(queue, family, present, semaphore); }
                catch (const Failure& failure) { SwitchOff(std::string(failure.what) + " (" + std::to_string(failure.result) + ")"); }
                catch (const std::string& reason) { SwitchOff(reason); }
                catch (...) { SwitchOff("exception"); }
            }
            catch (...) {}                                  // no memory for the log line
            return false;
        }
    }

    // --- called by layer.cpp ---

    std::int32_t OnPresent(void* queue, std::uint32_t family, const void* presentInfo, void* nextPresent)
    {
        const auto next = reinterpret_cast<PFN_QueuePresentKHR>(nextPresent);
        const auto* const present = static_cast<const VkPresentInfoKHR*>(presentInfo);
        if (g_haveObjects)
            CleanUp();
        if (!g_visible)
            return next(queue, present);
        void* semaphore = nullptr;
        if (present == nullptr || !DrawCatching(queue, family, *present, semaphore))
            return next(queue, present);
        VkPresentInfoKHR adjusted = *present;
        adjusted.waitSemaphoreCount = 1;
        adjusted.pWaitSemaphores = &semaphore;
        return next(queue, &adjusted);
    }

    void OnSwapchain(void* device, const void* createInfo, void* swapchain)
    {
        try { RememberSwapchain(device, *static_cast<const VkSwapchainCreateInfoKHR*>(createInfo), swapchain); }
        catch (...) {}
    }

    void OnSwapchainImages(void* swapchain, const std::uint32_t* count, void* images)
    {
        try { RememberImages(swapchain, count, static_cast<void* const*>(images)); }
        catch (...) {}
    }

    void OnSwapchainDestroyed(void* swapchain)
    {
        try { ForgetSwapchain(swapchain); }
        catch (...) {}
    }

    void OnDevice(void* device, const void* memoryProperties)
    {
        try { RememberDevice(device, *static_cast<const VkPhysicalDeviceMemoryProperties*>(memoryProperties)); }
        catch (...) {}
    }

    void OnDeviceDestroyed(void* device)
    {
        try { ForgetDevice(device); }
        catch (...) {}
    }
}

// --- called by the core, one thread ---

extern "C" __declspec(dllexport) void __cdecl EslOverlaySet1(const wchar_t* text)
{
    using namespace EslNote;
    if (text == nullptr)
    {
        g_visible = false;
        return;
    }
    try
    {
        std::lock_guard<std::mutex> lock(g_recordMutex);
        if (g_text != text)
        {
            g_text = text;
            ++g_textVersion;
        }
        g_visible = true;
    }
    catch (...) {}
}

extern "C" __declspec(dllexport) int __cdecl EslOverlayLog1(char* line, int size)
{
    using namespace EslNote;
    std::lock_guard<std::mutex> lock(g_recordMutex);
    if (g_pendingLog.empty() || line == nullptr || size < 2)
        return 0;
    const std::string text = std::move(g_pendingLog.front());
    g_pendingLog.erase(g_pendingLog.begin());
    const int length = (std::min)(static_cast<int>(text.size()), size - 1);
    std::memcpy(line, text.data(), static_cast<std::size_t>(length));
    line[length] = 0;
    return length;
}
