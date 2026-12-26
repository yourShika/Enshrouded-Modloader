// The line in the main menu on a real GPU: esl_overlay.dll as an implicit layer, found the way the game
// finds it (VK_ADD_IMPLICIT_LAYER_PATH), with the validation layer below it. It draws into the swapchain
// of a window that is never shown, reads the images back and saves them as pictures. Not part of the
// automatic tests; start it by hand while no game runs:
//
//   1. compile it with the include folder of the Vulkan SDK, as enshrouded.exe in an own folder: the
//      layer acts only in a process of that name
//   2. enshrouded.exe <part of the GPU's name> <folder for the pictures> <layer folders, split by ;>
//
// Compiled with /DWITH_LOADER and dinput8.lib it tests the whole way instead: dinput8.dll and esl beside
// the program start as in the game, the program writes enshrouded.log, and the line has to come and go.
//
// The validation layer comes from %VULKAN_SDK%\Bin. Exit code 0 = everything passed.
// Origin: tests/ui/two_layers_gpu.cpp of Enshrouded Loot Magnet 2.0.0.

#define VK_NO_PROTOTYPES
#define VK_USE_PLATFORM_WIN32_KHR
#include <vulkan/vulkan.h>

#include <algorithm>

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

#include "../overlay/overlay_api.h"

namespace
{
    int g_checks = 0, g_failures = 0;
    void Check(bool ok, const char* what)
    {
        ++g_checks;
        g_failures += ok ? 0 : 1;
        std::printf("  [%s] %s\n", ok ? "ok" : "FAIL", what);
    }

    std::uint32_t kWidth = 1280, kHeight = 720;
    VkFormat g_format = VK_FORMAT_B8G8R8A8_UNORM;
    VkColorSpaceKHR g_space = VK_COLOR_SPACE_SRGB_NONLINEAR_KHR;
    std::string g_gpu;
    bool g_pin = true;

#define VK_FUNCTIONS(X) \
    X(EnumeratePhysicalDevices) X(GetPhysicalDeviceProperties) X(GetPhysicalDeviceMemoryProperties) \
    X(GetPhysicalDeviceQueueFamilyProperties) X(GetPhysicalDeviceSurfaceSupportKHR) X(CreateWin32SurfaceKHR) X(DestroySurfaceKHR) \
    X(GetPhysicalDeviceSurfaceCapabilitiesKHR) X(GetPhysicalDeviceSurfaceFormatsKHR) X(CreateDebugUtilsMessengerEXT) X(DestroyDebugUtilsMessengerEXT) X(CreateDevice) X(DestroyDevice) X(DestroyInstance) \
    X(GetDeviceQueue) X(CreateSwapchainKHR) X(DestroySwapchainKHR) X(GetSwapchainImagesKHR) X(AcquireNextImageKHR) X(QueuePresentKHR) \
    X(CreateSemaphore) X(DestroySemaphore) X(CreateFence) X(DestroyFence) X(WaitForFences) X(ResetFences) X(CreateCommandPool) \
    X(DestroyCommandPool) X(AllocateCommandBuffers) X(BeginCommandBuffer) X(EndCommandBuffer) X(QueueSubmit) X(DeviceWaitIdle) \
    X(CmdPipelineBarrier) X(CmdClearColorImage) X(CmdCopyImageToBuffer) X(CreateBuffer) X(DestroyBuffer) X(GetBufferMemoryRequirements) \
    X(AllocateMemory) X(FreeMemory) X(BindBufferMemory) X(MapMemory)
#define X(name) PFN_vk##name name = nullptr;
    struct Functions { VK_FUNCTIONS(X) } vk;
#undef X
    PFN_vkGetInstanceProcAddr g_getInstanceProcAddr = nullptr;

    void Need(VkResult result, const char* what)
    {
        if (result != VK_SUCCESS)
        {
            std::printf("  [FAIL] %s returned %d\n", what, result);
            std::exit(3);
        }
    }

    int g_validationErrors = 0;
    VkBool32 VKAPI_CALL OnMessage(VkDebugUtilsMessageSeverityFlagBitsEXT severity, VkDebugUtilsMessageTypeFlagsEXT, const VkDebugUtilsMessengerCallbackDataEXT* data, void*)
    {
        if ((severity & VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT) != 0)
        {
            ++g_validationErrors;
            std::printf("  validation: %s\n", data->pMessage);
        }
        return VK_FALSE;
    }

    // The game: one device, one queue, one swapchain, one frame in flight.
    struct Game
    {
        VkInstance instance = VK_NULL_HANDLE;
        VkDebugUtilsMessengerEXT messenger = VK_NULL_HANDLE;
        VkSurfaceKHR surface = VK_NULL_HANDLE;
        VkPhysicalDevice physicalDevice = VK_NULL_HANDLE;
        VkDevice device = VK_NULL_HANDLE;
        VkQueue queue = VK_NULL_HANDLE;
        std::uint32_t family = 0;
        VkSwapchainKHR swapchain = VK_NULL_HANDLE;
        std::vector<VkImage> images;
        std::vector<VkSemaphore> rendered;           // per image
        VkSemaphore acquired[2] = {};
        VkFence fences[2] = {};
        VkCommandPool pool = VK_NULL_HANDLE;
        VkCommandBuffer commands[2] = {};
        std::uint32_t frame = 0;
        VkBuffer buffer = VK_NULL_HANDLE;
        VkDeviceMemory memory = VK_NULL_HANDLE;
        const std::uint32_t* pixels = nullptr;
        bool offered = false;                        // the surface has this format and colour space
    };

    void CreateSwapchain(Game& g)
    {
        VkSurfaceCapabilitiesKHR capabilities{};
        Need(vk.GetPhysicalDeviceSurfaceCapabilitiesKHR(g.physicalDevice, g.surface, &capabilities), "vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
        VkSwapchainCreateInfoKHR info{ VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR };
        info.surface = g.surface;
        info.minImageCount = (std::max)(3u, capabilities.minImageCount);
        info.imageFormat = g_format;
        info.imageColorSpace = g_space;
        info.imageExtent = capabilities.currentExtent;
        info.imageArrayLayers = 1;
        info.imageUsage = VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT;
        info.preTransform = capabilities.currentTransform;
        info.compositeAlpha = VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR;
        info.presentMode = VK_PRESENT_MODE_FIFO_KHR;
        info.clipped = VK_FALSE;                     // a hidden window must still be rendered
        info.oldSwapchain = g.swapchain;
        if (info.imageExtent.width != kWidth || info.imageExtent.height != kHeight)
            Need(VK_ERROR_INITIALIZATION_FAILED, "window size");
        VkSwapchainKHR created = VK_NULL_HANDLE;
        Need(vk.CreateSwapchainKHR(g.device, &info, nullptr, &created), "vkCreateSwapchainKHR");
        if (g.swapchain != VK_NULL_HANDLE)
        {
            // Like a game that waits for its own work only: the layer has to care for its own.
            Need(vk.WaitForFences(g.device, 2, g.fences, VK_TRUE, UINT64_MAX), "vkWaitForFences");
            vk.DestroySwapchainKHR(g.device, g.swapchain, nullptr);
        }
        g.swapchain = created;
        std::uint32_t count = 0;
        Need(vk.GetSwapchainImagesKHR(g.device, g.swapchain, &count, nullptr), "vkGetSwapchainImagesKHR");
        g.images.resize(count);
        Need(vk.GetSwapchainImagesKHR(g.device, g.swapchain, &count, g.images.data()), "vkGetSwapchainImagesKHR");
        const VkSemaphoreCreateInfo semaphore{ VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
        while (g.rendered.size() < count)
        {
            g.rendered.push_back(VK_NULL_HANDLE);
            Need(vk.CreateSemaphore(g.device, &semaphore, nullptr, &g.rendered.back()), "vkCreateSemaphore");
        }
    }

    void Create(Game& g, HWND window, const std::vector<const char*>& layers)
    {
        VkDebugUtilsMessengerCreateInfoEXT messenger{ VK_STRUCTURE_TYPE_DEBUG_UTILS_MESSENGER_CREATE_INFO_EXT };
        messenger.messageSeverity = VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT;
        messenger.messageType = VK_DEBUG_UTILS_MESSAGE_TYPE_VALIDATION_BIT_EXT;
        messenger.pfnUserCallback = &OnMessage;
        VkApplicationInfo application{ VK_STRUCTURE_TYPE_APPLICATION_INFO };
        application.apiVersion = VK_API_VERSION_1_3;
        const char* const instanceExtensions[] = { "VK_KHR_surface", "VK_KHR_win32_surface", "VK_EXT_debug_utils", "VK_EXT_swapchain_colorspace" };
        VkInstanceCreateInfo instance{ VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO };
        instance.pNext = &messenger;
        instance.pApplicationInfo = &application;
        instance.enabledLayerCount = static_cast<std::uint32_t>(layers.size());
        instance.ppEnabledLayerNames = layers.data();
        instance.enabledExtensionCount = 4;
        instance.ppEnabledExtensionNames = instanceExtensions;
        const auto createInstance = reinterpret_cast<PFN_vkCreateInstance>(g_getInstanceProcAddr(nullptr, "vkCreateInstance"));
        Need(createInstance(&instance, nullptr, &g.instance), "vkCreateInstance (-6: a layer was not found)");
#define X(name) if ((vk.name = reinterpret_cast<PFN_vk##name>(g_getInstanceProcAddr(g.instance, "vk" #name))) == nullptr) Need(VK_ERROR_INCOMPATIBLE_DRIVER, "vk" #name);
        VK_FUNCTIONS(X)
#undef X
        Need(vk.CreateDebugUtilsMessengerEXT(g.instance, &messenger, nullptr, &g.messenger), "vkCreateDebugUtilsMessengerEXT");
        VkWin32SurfaceCreateInfoKHR surface{ VK_STRUCTURE_TYPE_WIN32_SURFACE_CREATE_INFO_KHR };
        surface.hinstance = GetModuleHandleW(nullptr);
        surface.hwnd = window;
        Need(vk.CreateWin32SurfaceKHR(g.instance, &surface, nullptr, &g.surface), "vkCreateWin32SurfaceKHR");

        std::uint32_t count = 0;
        vk.EnumeratePhysicalDevices(g.instance, &count, nullptr);
        std::vector<VkPhysicalDevice> devices(count);
        vk.EnumeratePhysicalDevices(g.instance, &count, devices.data());
        for (VkPhysicalDevice candidate : devices)
        {
            std::uint32_t families = 0;
            vk.GetPhysicalDeviceQueueFamilyProperties(candidate, &families, nullptr);
            std::vector<VkQueueFamilyProperties> properties(families);
            vk.GetPhysicalDeviceQueueFamilyProperties(candidate, &families, properties.data());
            VkPhysicalDeviceProperties named{};
            vk.GetPhysicalDeviceProperties(candidate, &named);
            if (std::strstr(named.deviceName, g_gpu.c_str()) == nullptr)
                continue;
            for (std::uint32_t i = 0; i < families && g.physicalDevice == VK_NULL_HANDLE; ++i)
            {
                VkBool32 presents = VK_FALSE;
                vk.GetPhysicalDeviceSurfaceSupportKHR(candidate, i, g.surface, &presents);
                if (presents == VK_TRUE && (properties[i].queueFlags & VK_QUEUE_GRAPHICS_BIT) != 0)
                {
                    g.physicalDevice = candidate;
                    g.family = i;
                }
            }
        }
        if (g.physicalDevice == VK_NULL_HANDLE)
            Need(VK_ERROR_INCOMPATIBLE_DRIVER, "a GPU that can present");
        VkPhysicalDeviceProperties properties{};
        vk.GetPhysicalDeviceProperties(g.physicalDevice, &properties);
        std::printf("  GPU: %s\n", properties.deviceName);

        const float priority = 1.0f;
        VkDeviceQueueCreateInfo queue{ VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO };
        queue.queueFamilyIndex = g.family;
        queue.queueCount = 1;
        queue.pQueuePriorities = &priority;
        const char* const deviceExtension = "VK_KHR_swapchain";
        VkDeviceCreateInfo device{ VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO };
        device.queueCreateInfoCount = device.enabledExtensionCount = 1;
        device.pQueueCreateInfos = &queue;
        device.ppEnabledExtensionNames = &deviceExtension;
        Need(vk.CreateDevice(g.physicalDevice, &device, nullptr, &g.device), "vkCreateDevice");
        vk.GetDeviceQueue(g.device, g.family, 0, &g.queue);
        vk.GetPhysicalDeviceSurfaceFormatsKHR(g.physicalDevice, g.surface, &count, nullptr);
        std::vector<VkSurfaceFormatKHR> formats(count);
        vk.GetPhysicalDeviceSurfaceFormatsKHR(g.physicalDevice, g.surface, &count, formats.data());
        g.offered = std::any_of(formats.begin(), formats.end(), [](const VkSurfaceFormatKHR& f) { return f.format == g_format && f.colorSpace == g_space; });
        CreateSwapchain(g);

        VkCommandPoolCreateInfo pool{ VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO };
        pool.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
        pool.queueFamilyIndex = g.family;
        Need(vk.CreateCommandPool(g.device, &pool, nullptr, &g.pool), "vkCreateCommandPool");
        VkCommandBufferAllocateInfo commands{ VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO };
        commands.commandPool = g.pool;
        commands.commandBufferCount = 2;
        Need(vk.AllocateCommandBuffers(g.device, &commands, g.commands), "vkAllocateCommandBuffers");
        const VkSemaphoreCreateInfo semaphore{ VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
        VkFenceCreateInfo fence{ VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
        fence.flags = VK_FENCE_CREATE_SIGNALED_BIT;
        for (int i = 0; i < 2; ++i)
        {
            Need(vk.CreateSemaphore(g.device, &semaphore, nullptr, &g.acquired[i]), "vkCreateSemaphore");
            Need(vk.CreateFence(g.device, &fence, nullptr, &g.fences[i]), "vkCreateFence");
        }

        VkBufferCreateInfo buffer{ VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO };
        buffer.size = kWidth * kHeight * 4;
        buffer.usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT;
        Need(vk.CreateBuffer(g.device, &buffer, nullptr, &g.buffer), "vkCreateBuffer");
        VkMemoryRequirements requirements{};
        vk.GetBufferMemoryRequirements(g.device, g.buffer, &requirements);
        VkPhysicalDeviceMemoryProperties memory{};
        vk.GetPhysicalDeviceMemoryProperties(g.physicalDevice, &memory);
        constexpr VkMemoryPropertyFlags kHost = VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT;
        VkMemoryAllocateInfo allocation{ VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO };
        allocation.allocationSize = requirements.size;
        while (allocation.memoryTypeIndex < memory.memoryTypeCount && ((requirements.memoryTypeBits >> allocation.memoryTypeIndex & 1) == 0 ||
            (memory.memoryTypes[allocation.memoryTypeIndex].propertyFlags & kHost) != kHost))
            ++allocation.memoryTypeIndex;
        Need(vk.AllocateMemory(g.device, &allocation, nullptr, &g.memory), "vkAllocateMemory");
        Need(vk.BindBufferMemory(g.device, g.buffer, g.memory, 0), "vkBindBufferMemory");
        void* mapped = nullptr;
        Need(vk.MapMemory(g.device, g.memory, 0, VK_WHOLE_SIZE, 0, &mapped), "vkMapMemory");
        g.pixels = static_cast<const std::uint32_t*>(mapped);
    }

    void Destroy(Game& g)
    {
        Need(vk.DeviceWaitIdle(g.device), "vkDeviceWaitIdle");
        vk.FreeMemory(g.device, g.memory, nullptr);
        vk.DestroyBuffer(g.device, g.buffer, nullptr);
        vk.DestroyCommandPool(g.device, g.pool, nullptr);
        for (int i = 0; i < 2; ++i)
        {
            vk.DestroyFence(g.device, g.fences[i], nullptr);
            vk.DestroySemaphore(g.device, g.acquired[i], nullptr);
        }
        vk.DestroySwapchainKHR(g.device, g.swapchain, nullptr);
        for (VkSemaphore semaphore : g.rendered)
            vk.DestroySemaphore(g.device, semaphore, nullptr);
        vk.DestroyDevice(g.device, nullptr);         // validation complains about every object left behind
        vk.DestroySurfaceKHR(g.instance, g.surface, nullptr);
        vk.DestroyDebugUtilsMessengerEXT(g.instance, g.messenger, nullptr);
        vk.DestroyInstance(g.instance, nullptr);
    }

    // One frame: clears the image, or copies what is still in it from an earlier present.
    void Frame(Game& g, bool readBack)
    {
        const std::uint32_t slot = g.frame++ % 2;
        Need(vk.WaitForFences(g.device, 1, &g.fences[slot], VK_TRUE, 5'000'000'000ull), "vkWaitForFences");
        Need(vk.ResetFences(g.device, 1, &g.fences[slot]), "vkResetFences");
        std::uint32_t image = 0;
        Need(vk.AcquireNextImageKHR(g.device, g.swapchain, 5'000'000'000ull, g.acquired[slot], VK_NULL_HANDLE, &image), "vkAcquireNextImageKHR");
        const VkCommandBuffer commands = g.commands[slot];
        VkCommandBufferBeginInfo begin{ VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO };
        begin.flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
        Need(vk.BeginCommandBuffer(commands, &begin), "vkBeginCommandBuffer");
        VkImageMemoryBarrier barrier{ VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER };
        barrier.dstAccessMask = readBack ? VK_ACCESS_TRANSFER_READ_BIT : VK_ACCESS_TRANSFER_WRITE_BIT;
        barrier.oldLayout = readBack ? VK_IMAGE_LAYOUT_PRESENT_SRC_KHR : VK_IMAGE_LAYOUT_UNDEFINED;
        barrier.newLayout = readBack ? VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL : VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        barrier.srcQueueFamilyIndex = barrier.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        barrier.image = g.images[image];
        barrier.subresourceRange = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };
        vk.CmdPipelineBarrier(commands, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0, nullptr, 0, nullptr, 1, &barrier);
        if (readBack)
        {
            VkBufferImageCopy copy{};
            copy.imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 };
            copy.imageExtent = { kWidth, kHeight, 1 };
            vk.CmdCopyImageToBuffer(commands, g.images[image], barrier.newLayout, g.buffer, 1, &copy);
        }
        else
        {
            const VkClearColorValue black{ { 0.0f, 0.25f, 0.5f, 1.0f } };
            vk.CmdClearColorImage(commands, g.images[image], barrier.newLayout, &black, 1, &barrier.subresourceRange);
        }
        barrier.srcAccessMask = barrier.dstAccessMask;
        barrier.dstAccessMask = 0;
        barrier.oldLayout = barrier.newLayout;
        barrier.newLayout = VK_IMAGE_LAYOUT_PRESENT_SRC_KHR;
        vk.CmdPipelineBarrier(commands, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, 0, 0, nullptr, 0, nullptr, 1, &barrier);
        Need(vk.EndCommandBuffer(commands), "vkEndCommandBuffer");
        const VkPipelineStageFlags stage = VK_PIPELINE_STAGE_TRANSFER_BIT;
        VkSubmitInfo submit{ VK_STRUCTURE_TYPE_SUBMIT_INFO };
        submit.waitSemaphoreCount = submit.commandBufferCount = submit.signalSemaphoreCount = 1;
        submit.pWaitSemaphores = &g.acquired[slot];
        submit.pWaitDstStageMask = &stage;
        submit.pCommandBuffers = &commands;
        submit.pSignalSemaphores = &g.rendered[image];
        Need(vk.QueueSubmit(g.queue, 1, &submit, g.fences[slot]), "vkQueueSubmit");
        VkPresentInfoKHR present{ VK_STRUCTURE_TYPE_PRESENT_INFO_KHR };
        present.waitSemaphoreCount = present.swapchainCount = 1;
        present.pWaitSemaphores = &g.rendered[image];
        present.pSwapchains = &g.swapchain;
        present.pImageIndices = &image;
        Need(vk.QueuePresentKHR(g.queue, &present), "vkQueuePresentKHR");
    }

    // Presents until every image has the current look, then counts the pixels that are not background.
    std::size_t DrawnPixels(Game& g)
    {
        for (std::size_t i = 0; i < g.images.size() * 4; ++i)
            Frame(g, false);
        Frame(g, true);
        Need(vk.DeviceWaitIdle(g.device), "vkDeviceWaitIdle");
        return static_cast<std::size_t>(std::count_if(g.pixels, g.pixels + kWidth * kHeight, [&](std::uint32_t pixel) { return pixel != g.pixels[kWidth * kHeight - 1]; }));
    }

    void Save(const Game& g, const std::string& path)
    {
        BITMAPFILEHEADER file{};
        BITMAPINFOHEADER info{};
        info.biSize = sizeof info;
        info.biWidth = static_cast<LONG>(kWidth);
        info.biHeight = -static_cast<LONG>(kHeight);
        info.biPlanes = 1;
        info.biBitCount = 32;
        file.bfType = 0x4D42;
        file.bfOffBits = sizeof file + sizeof info;
        file.bfSize = file.bfOffBits + kWidth * kHeight * 4;
        FILE* out = nullptr;
        if (fopen_s(&out, path.c_str(), "wb") != 0)
            return;
        std::fwrite(&file, sizeof file, 1, out);
        std::fwrite(&info, sizeof info, 1, out);
        std::fwrite(g.pixels, 4, static_cast<std::size_t>(kWidth) * kHeight, out);
        std::fclose(out);
    }

    // Everything that is not background lies in the upper right corner.
    bool InCorner(const Game& g)
    {
        const std::uint32_t back = g.pixels[kWidth * kHeight - 1];
        for (std::uint32_t y = 0; y < kHeight; ++y)
            for (std::uint32_t x = 0; x < kWidth; ++x)
                if (g.pixels[y * kWidth + x] != back && (y > kHeight / 10 || x < kWidth / 2))
                    return false;
        return true;
    }

    int TakeLines(EslOverlayLogFn log)
    {
        char line[300];
        int count = 0;
        for (; log(line, sizeof line) > 0; ++count)
            std::printf("  log: %s\n", line);
        return count;
    }

    [[maybe_unused]] void Run(HWND window, const std::string& pictures, const char* name, std::uint32_t width, std::uint32_t height, VkFormat format,
             VkColorSpaceKHR space = VK_COLOR_SPACE_SRGB_NONLINEAR_KHR)
    {
        std::printf("%s, %u x %u\n", name, width, height);
        kWidth = width;
        kHeight = height;
        g_format = format;
        g_space = space;
        SetWindowPos(window, nullptr, 0, 0, static_cast<int>(width), static_cast<int>(height), SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOMOVE);
        Game game;
        Create(game, window, { "VK_LAYER_KHRONOS_validation" });
        HMODULE overlay = nullptr;                   // pinned as in the core: vkDestroyInstance frees the layer
        GetModuleHandleExW(g_pin ? GET_MODULE_HANDLE_EX_FLAG_PIN : GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, ESL_OVERLAY_DLL, &overlay);
        const auto set = overlay != nullptr ? reinterpret_cast<EslOverlaySetFn>(GetProcAddress(overlay, ESL_OVERLAY_SET_NAME)) : nullptr;
        const auto log = overlay != nullptr ? reinterpret_cast<EslOverlayLogFn>(GetProcAddress(overlay, ESL_OVERLAY_LOG_NAME)) : nullptr;
        Check(set != nullptr && log != nullptr, "the Vulkan loader found the layer");
        if (set == nullptr || log == nullptr)
            return;
        if (!game.offered)
            std::printf("  note: the surface does not list this format, results may not count\n");
        TakeLines(log);
        Check(DrawnPixels(game) == 0, "nothing without a text");
        set(L"ESL Loader: 2 Mods geladen");
        const std::size_t shown = DrawnPixels(game);
        Check(shown > 1000 && InCorner(game), "the line is in the upper right corner");
        Save(game, pictures + "\\" + name + ".bmp");
        if (space == VK_COLOR_SPACE_HDR10_ST2084_EXT)
        {
            // White at 250 nits is 0.602 in PQ, a little less for the off-white of the text.
            std::uint32_t brightest = 0;
            for (std::uint32_t i = 0; i < kWidth * kHeight; ++i)
                if (game.pixels[i] != game.pixels[kWidth * kHeight - 1])
                    brightest = (std::max)(brightest, game.pixels[i] >> 10 & 0x3FF);
            std::printf("  brightest green: %u of 1023\n", brightest);
            Check(brightest > 590 && brightest < 617, "HDR10: the text has the brightness of the game's own UI");
        }
        static bool first = true;
        Check(TakeLines(log) == (first ? 1 : 0), "one line in the log per new text");
        first = false;
        set(L"ESL Loader: 1 Mod geladen, 1 läuft nicht");
        Check(DrawnPixels(game) > shown && InCorner(game), "another text");
        Save(game, pictures + "\\" + name + "-kaputt.bmp");
        CreateSwapchain(game);
        Check(DrawnPixels(game) > shown, "after a new swapchain");
        set(nullptr);
        TakeLines(log);
        Check(DrawnPixels(game) == 0, "gone when the world starts");
        Check(TakeLines(log) == 1, "and freed");
        set(L"ESL Loader: 2 Mods geladen");
        Check(DrawnPixels(game) == shown, "back in the menu");
        Destroy(game);                               // with the line on: the layer frees what it made
        Check(GetModuleHandleW(ESL_OVERLAY_DLL) != nullptr, "the layer stays loaded");
        if (!g_pin)
            return;
        set(nullptr);
        TakeLines(log);
        Check(g_validationErrors == 0, "no validation error");
    }
}

#ifdef WITH_LOADER
extern "C" HRESULT WINAPI DirectInput8Create(HINSTANCE, DWORD, const IID&, void**, void*);   // the import that loads the proxy

namespace
{
    bool Wait(Game& game, bool wanted)
    {
        for (int i = 0; i < 60; ++i, Sleep(100))
            if ((DrawnPixels(game) > 1000) == wanted)
                return true;
        return false;
    }

    void RunWithLoader(HWND window, const std::string& pictures)
    {
        kWidth = 1920;
        kHeight = 1080;
        SetWindowPos(window, nullptr, 0, 0, 1920, 1080, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOMOVE);
        // As the game does it: open for the whole time, written line by line.
        const HANDLE log = CreateFileW(L"enshrouded.log", GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        const auto write = [&](const char* line) { DWORD n = 0; WriteFile(log, line, static_cast<DWORD>(std::strlen(line)), &n, nullptr); };
        Game game;
        Create(game, window, { "VK_LAYER_KHRONOS_validation" });
        Check(GetModuleHandleW(ESL_OVERLAY_DLL) != nullptr, "the loader made the layer known");
        Sleep(1500);
        Check(DrawnPixels(game) == 0, "nothing before the menu");
        write("[I 00:00:09,927] [GameUi] Entered PreGame\n");
        Check(Wait(game, true) && InCorner(game), "the line comes with the menu");
        Save(game, pictures + "\\loader.bmp");
        write("[I 00:00:17,943] [pregame] start destruction step Search\n[I 00:00:17,943] [play] start creation step Init\n");
        Check(Wait(game, false), "the line goes with the world");
        write("[I 00:59:17,943] [GameUi] Entered PreGame\n");
        Check(Wait(game, true), "back in the menu");
        Destroy(game);
        Check(g_validationErrors == 0, "no validation error");
        CloseHandle(log);
    }
}
#endif

int wmain(int argc, wchar_t** argv)
{
#ifdef WITH_LOADER
    if (argc == 0)
        DirectInput8Create(nullptr, 0, IID{}, nullptr, nullptr);
#endif
    if (argc != 4)
        return 2;
    std::setvbuf(stdout, nullptr, _IONBF, 0);
    g_pin = GetEnvironmentVariableW(L"OVERLAY_NO_PIN", nullptr, 0) == 0;
    const auto narrow = [](const wchar_t* text) {
        std::string out;
        for (; *text != 0; ++text)
            out.push_back(static_cast<char>(*text));
        return out;
    };
    g_gpu = narrow(argv[1]);
    wchar_t sdk[MAX_PATH] = {};
    GetEnvironmentVariableW(L"VULKAN_SDK", sdk, MAX_PATH);
    // For this process alone, nothing is registered.
    SetEnvironmentVariableW(L"VK_ADD_LAYER_PATH", (std::wstring(sdk) + L"\\Bin").c_str());
#ifndef WITH_LOADER
    SetEnvironmentVariableW(L"VK_ADD_IMPLICIT_LAYER_PATH", argv[3]);
#endif
    const HMODULE loader = LoadLibraryExW(L"vulkan-1.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    g_getInstanceProcAddr = loader != nullptr ? reinterpret_cast<PFN_vkGetInstanceProcAddr>(GetProcAddress(loader, "vkGetInstanceProcAddr")) : nullptr;
    if (g_getInstanceProcAddr == nullptr)
        return 2;
    WNDCLASSW type{};
    type.lpfnWndProc = &DefWindowProcW;
    type.hInstance = GetModuleHandleW(nullptr);
    type.lpszClassName = L"overlay_gpu";
    RegisterClassW(&type);
    // Never shown, never active, no taskbar entry.
    const HWND window = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, type.lpszClassName, L"", WS_POPUP, 0, 0, 16, 16, nullptr, nullptr, type.hInstance, nullptr);
    const std::string pictures = narrow(argv[2]);
#ifdef WITH_LOADER
    RunWithLoader(window, pictures);
#else
    Run(window, pictures, "unorm-1080", 1920, 1080, VK_FORMAT_B8G8R8A8_UNORM);
    Run(window, pictures, "srgb-1080", 1920, 1080, VK_FORMAT_B8G8R8A8_SRGB);
    Run(window, pictures, "unorm-720", 1280, 720, VK_FORMAT_B8G8R8A8_UNORM);
    Run(window, pictures, "hdr10-1080", 1920, 1080, VK_FORMAT_A2B10G10R10_UNORM_PACK32, VK_COLOR_SPACE_HDR10_ST2084_EXT);
#endif
    std::printf("overlay_gpu: %d checks, %d failed\n", g_checks, g_failures);
    return g_failures == 0 ? 0 : 1;
}
