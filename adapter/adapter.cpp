// esl_shroudtopia.dll: loaded by the core only when a mod with entry.type "shroudtopia" is active.
// /MD like the mods, because C++ objects cross the border to them. No C++ type goes to the core.

#include <cstdint>
#include <vector>

#include "shroudtopia_host.h"

using EslAdapter::ShroudtopiaMod;

extern "C" __declspec(dllexport) int32_t ESL_CALL EslAdapterOpen1(const EslHost* host, const EslAdapterMod* info, EslMod* out)
{
    try
    {
        ShroudtopiaMod* mod = new ShroudtopiaMod();   // never destroyed, as the mod is never unloaded
        const int32_t result = mod->Create(host, *info);
        if (result != ESL_OK)
            return result;
        if (!mod->FitsSide())
            return ESL_E_SIDE;
        out->struct_size = sizeof(EslMod);
        out->tick_ms = 500;
        out->self = mod;
        out->start = [](void* self) { return static_cast<ShroudtopiaMod*>(self)->Start(); };
        out->tick = [](void* self) { static_cast<ShroudtopiaMod*>(self)->Tick(); };
        out->stop = [](void* self) { static_cast<ShroudtopiaMod*>(self)->Stop(); };
        return ESL_OK;
    }
    catch (...)
    {
        host->log(host->ctx, ESL_LOG_ERROR, "C++ exception while the mod was created");
        return ESL_E_FAILED;
    }
}
