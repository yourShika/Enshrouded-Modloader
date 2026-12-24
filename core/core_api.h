#pragma once
// The only contact between the proxy (dinput8.dll) and esl_core.dll. A change of the meaning gets a
// new export name, so that a proxy and a core of different versions simply do not find each other.
//
// Called once, on the main thread before the entry point of the exe, or on a worker thread if the
// proxy was loaded late. Never under the loader lock. Never throws. The core also loads the DLLs
// of dinput8-chain.ini.

#define ESL_CORE_START_NAME "EslCoreStart1"

typedef void(__cdecl* EslCoreStartFn)();
