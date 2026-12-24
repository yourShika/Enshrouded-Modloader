#pragma once
// Plain C border between esl_core.dll and esl_shroudtopia.dll. The adapter turns a mod written for
// Shroudtopia 0.1.1 into an EslMod; the core then treats it like every other mod.

#include "../sdk/esl_sdk.h"

#define ESL_ADAPTER_OPEN_NAME "EslAdapterOpen1"

typedef struct EslAdapterMod
{
    HMODULE module;                 /* the loaded mod DLL */
    const wchar_t* config_file;     /* <install>\esl\state\adapter\shroudtopia.json */
    const wchar_t* mods_dir;        /* <install>\esl\mods */
} EslAdapterMod;

/* Same results as EslModOpen. All pointers stay valid until the process ends. */
typedef int32_t(ESL_CALL* EslAdapterOpenFn)(const EslHost* host, const EslAdapterMod* mod, EslMod* out);
