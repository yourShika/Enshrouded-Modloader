#pragma once
// The only contact between esl_core.dll and esl_overlay.dll. The Vulkan loader of the game loads the
// overlay, the core finds it with GetModuleHandle. A change of the meaning gets a new export name.

#define ESL_OVERLAY_DLL L"esl_overlay.dll"
#define ESL_OVERLAY_SET_NAME "EslOverlaySet1"
#define ESL_OVERLAY_LOG_NAME "EslOverlayLog1"

// Shows this line of text, or nothing with nullptr. Any thread, copies the text, never throws.
typedef void(__cdecl* EslOverlaySetFn)(const wchar_t* text);
// Takes the oldest line for the log (ASCII, cut to size). Returns its length, 0 = no more lines.
typedef int(__cdecl* EslOverlayLogFn)(char* line, int size);
