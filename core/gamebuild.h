#pragma once
// Which build of the game is installed, as Steam knows it.

#include <string>

namespace Esl
{
    // Build id from the app manifest of Steam, or "unknown". The launcher has the same rule in
    // launcher/Esl.Core/Steam.cs; both are tested with tests/fixtures/game-build.json.
    std::string SteamBuild(const std::wstring& install, bool server);
}
