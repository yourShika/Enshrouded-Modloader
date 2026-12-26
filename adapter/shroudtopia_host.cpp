#include <cstdint>
#include <vector>

#include "shroudtopia_host.h"

#include <cstddef>
#include <cstdlib>
#include <limits>
#include <optional>

#include "../core/files.h"
#include "../sdk/esl_shroudtopia_shim.h"

// Layout of Shroudtopia 0.1.1 as found in shroudtopia.dll (loader.md 2.1 and 2.3).
static_assert(sizeof(std::string) == 32 && sizeof(std::function<void()>) == 64);
static_assert(offsetof(ModContext, shroudtopia) == 0 && offsetof(ModContext, game) == 0x80);
static_assert(offsetof(ModContext, game.isClient) == 0xA0 && offsetof(ModContext, game.isServer) == 0xA1);
static_assert(offsetof(ModContext, config) == 0xA8 && offsetof(ModContext, memory) == 0x328);
static_assert(offsetof(ModContext, Log) == 0x5A8 && offsetof(ModContext, registeredMods) == 0x5E8);
static_assert(offsetof(ModContext, loadedMods) == 0x628 && sizeof(ModContext) == 0x668);
static_assert(sizeof(ModMetaData) == 0xA8 && offsetof(ModMetaData, hasClientSupport) == 0xA0);
static_assert(offsetof(Mod, loaded) == 8 && offsetof(Mod, active) == 9 && sizeof(Mod) == 16);

namespace EslAdapter
{
    namespace
    {
        using Esl::Json;

        // One reader per type of the interface. A value of another type counts as missing.
        std::optional<bool> Read(const Json& json, bool)
        {
            return json.IsBool() ? std::optional<bool>(json.boolean) : std::nullopt;
        }

        std::optional<std::string> Read(const Json& json, const std::string&)
        {
            return json.IsString() ? std::optional<std::string>(json.text) : std::nullopt;
        }

        std::optional<float> Read(const Json& json, float)
        {
            if (json.kind != Json::Kind::Number)
                return std::nullopt;
            return std::strtof(json.text.c_str(), nullptr);
        }

        std::optional<int> Read(const Json& json, int)
        {
            if (json.kind != Json::Kind::Number)
                return std::nullopt;
            const double value = std::strtod(json.text.c_str(), nullptr);
            if (value < std::numeric_limits<int>::min() || value > std::numeric_limits<int>::max())
                return std::nullopt;
            return static_cast<int>(value);
        }

        std::optional<uint64_t> Read(const Json& json, uint64_t)
        {
            std::uint64_t value = 0;
            return json.ToUnsigned(value) ? std::optional<uint64_t>(value) : std::nullopt;
        }

        template <typename T>
        std::optional<std::vector<T>> Read(const Json& json, const std::vector<T>&)
        {
            if (!json.IsArray())
                return std::nullopt;
            std::vector<T> out;
            for (const Json& item : json.items)
            {
                const std::optional<T> value = Read(item, T{});
                if (!value)
                    return std::nullopt;
                out.push_back(*value);
            }
            return out;
        }

        std::string PathFor(const wchar_t* absolute, const char* relative)
        {
            const std::string path = EslShim::AnsiPath(absolute);
            return path.empty() ? relative : path;
        }
    }

    void ShroudtopiaMod::Log(int32_t level, const std::string& text) const
    {
        m_host->log(m_host->ctx, level, text.c_str());
    }

    const Json* ShroudtopiaMod::Setting(const char* modKey, const char* key) const
    {
        const Json* mods = m_config.Find("mods");
        const Json* block = mods != nullptr && modKey != nullptr ? mods->Find(modKey) : nullptr;
        return block != nullptr && key != nullptr ? block->Find(key) : nullptr;
    }

    void ShroudtopiaMod::SetConfigGetters()
    {
        const auto set = [this](auto& getter, auto sample) {
            using Value = decltype(sample);
            getter = [this](const char* modKey, const char* key, Value fallback) -> Value {
                const Json* json = Setting(modKey, key);
                const std::optional<Value> value = json != nullptr ? Read(*json, fallback) : std::nullopt;
                return value ? *value : fallback;
            };
        };
        auto& config = m_context.config;
        set(config.GetBool, bool{});
        set(config.GetBoolArray, std::vector<bool>{});
        set(config.GetString, std::string{});
        set(config.GetStringArray, std::vector<std::string>{});
        set(config.GetInt, int{});
        set(config.GetIntArray, std::vector<int>{});
        set(config.GetFloat, float{});
        set(config.GetFloatArray, std::vector<float>{});
        set(config.GetUint64, uint64_t{});
        set(config.GetUint64Array, std::vector<uint64_t>{});
    }

    int32_t ShroudtopiaMod::Create(const EslHost* host, const EslAdapterMod& info)
    {
        m_host = host;
        const auto factory = reinterpret_cast<Mod* (*)()>(GetProcAddress(info.module, "CreateModInstance"));
        if (factory == nullptr)
        {
            Log(ESL_LOG_ERROR, "the DLL has no export CreateModInstance");
            return ESL_E_ABI;
        }
        // A build with the SDK takes the claim itself; a second claim here would switch it off.
        m_claimsItself = GetProcAddress(info.module, ESL_ENTRY_NAME) != nullptr;

        std::string text;
        if (Esl::ReadFileBytes(info.config_file, text, Esl::kMaxTextFile) != Esl::ReadResult::Ok || !Esl::ParseJson(text, m_config))
            Log(ESL_LOG_WARN, "adapter\\shroudtopia.json cannot be read, the mod gets its defaults");

        m_context.shroudtopia.version = "0.1.1";
        m_context.shroudtopia.config_file = PathFor(info.config_file, "esl\\state\\adapter\\shroudtopia.json");
        m_context.shroudtopia.log_file = "";
        m_context.shroudtopia.mod_folder = PathFor(info.mods_dir, "esl\\mods");
        m_context.game.version = host->game_build;
        m_context.game.isClient = host->side == ESL_SIDE_CLIENT;
        m_context.game.isServer = host->side == ESL_SIDE_SERVER;
        m_context.Log = [this](const char* line) {
            if (line != nullptr)
                Log(ESL_LOG_INFO, line);
        };
        SetConfigGetters();
        SetMemoryHelpers();

        m_mod = factory();
        if (m_mod == nullptr)
            return ESL_E_FAILED;
        const ModMetaData data = m_mod->GetMetaData();
        Log(ESL_LOG_INFO, "Shroudtopia mod " + data.name + " " + data.version + ", made for " + data.targetShroudtopiaVersion);
        m_context.registeredMods[data.name] = m_mod;
        return ESL_OK;
    }

    bool ShroudtopiaMod::FitsSide()
    {
        const ModMetaData data = m_mod->GetMetaData();
        return m_context.game.isServer ? data.hasServerSupport : data.hasClientSupport;
    }

    void ShroudtopiaMod::Load()
    {
        m_mod->Load(&m_context);
        m_mod->loaded = true;
        m_context.loadedMods.insert(m_mod);
    }

    int32_t ShroudtopiaMod::Start()
    {
        if (!m_claimsItself && !EslClaimMod(Esl::Wide(m_host->mod_id).c_str()))
            return ESL_E_DUPLICATE;
        try
        {
            Load();
            m_mod->Activate(&m_context);
            return ESL_OK;
        }
        catch (...)
        {
            Log(ESL_LOG_ERROR, "C++ exception in Load or Activate");
            return ESL_E_FAILED;
        }
    }

    void ShroudtopiaMod::Tick()
    {
        if (m_failed)
            return;
        try
        {
            // As in Shroudtopia: a mod that did not become active is asked again in every pass.
            if (!m_mod->active)
                m_mod->Activate(&m_context);
            m_mod->Update(&m_context);
        }
        catch (...)
        {
            m_failed = true;
            Log(ESL_LOG_ERROR, "C++ exception in Update, mod stopped");
            m_host->set_status(m_host->ctx, ESL_STATUS_FAILED, "Interner Fehler, die Mod wurde angehalten.");
        }
    }

    void ShroudtopiaMod::Stop()
    {
        try
        {
            m_mod->Deactivate(&m_context);
        }
        catch (...)
        {
            Log(ESL_LOG_ERROR, "C++ exception in Deactivate");
        }
    }
}
