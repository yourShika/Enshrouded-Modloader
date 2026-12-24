#include "status.h"

#include <string_view>

#include "files.h"
#include "json.h"

namespace Esl
{
    std::string ForServer(std::string text)
    {
        constexpr std::pair<std::string_view, std::string_view> kWords[] = {
            { "Das Spiel ", "Der Server " }, { "das Spiel ", "den Server " },
            { "des Spiels ", "des Servers " }, { "im Spiel.", "auf dem Server." },
        };
        for (const auto& [from, to] : kWords)
            for (std::size_t at = 0; (at = text.find(from, at)) != std::string::npos; at += to.size())
                text.replace(at, from.size(), to);
        return text;
    }

    std::string StatusJson(const Status& status)
    {
        Json json = Json::Object();
        json.Set("schema", Json::Number(1));
        json.Set("pid", Json::Number(status.pid));
        json.Set("processCreated", Json::String(status.processCreated));
        json.Set("exe", Json::String(status.exe));
        json.Set("exeSize", Json::Number(status.exeSize));
        json.Set("gameBuild", Json::String(status.gameBuild));
        json.Set("loaderVersion", Json::String(ESL_VERSION_TEXT));
        json.Set("side", Json::String(status.server ? "server" : "client"));
        json.Set("mode", Json::String(status.mode));
        json.Set("profile", Json::String(status.profile));
        json.Set("fallbackReason", Json::String(status.fallbackReason));
        json.Set("ready", Json::Bool(status.ready));
        json.Set("updatedAt", Json::String(NowUtc()));
        Json& foreign = json.Set("foreign", Json::Array());
        for (const Foreign& entry : status.foreign)
        {
            Json item = Json::Object();
            item.Set("id", Json::String(entry.id));
            item.Set("file", Json::String(entry.file));
            item.Set("version", Json::String(entry.version));
            item.Set("note", Json::String(entry.note));
            foreign.items.push_back(std::move(item));
        }
        Json& mods = json.Set("mods", Json::Array());
        for (const ModStatus& mod : status.mods)
        {
            Json item = Json::Object();
            item.Set("id", Json::String(mod.id));
            item.Set("version", Json::String(mod.version));
            item.Set("sha256", Json::String(mod.sha256));
            item.Set("state", Json::String(mod.state));
            item.Set("status", Json::Number(static_cast<std::uint64_t>(mod.status)));
            item.Set("testedBuild", Json::Bool(mod.testedBuild));
            item.Set("reason", Json::String(mod.reason));
            item.Set("modText", Json::String(mod.modText));
            mods.items.push_back(std::move(item));
        }
        return WriteJson(json);
    }
}
