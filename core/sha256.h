#pragma once
#include <cstddef>
#include <string>

namespace Esl
{
    // SHA-256 (FIPS 180-4) as 64 lower-case hex digits. Own code: the core imports only KERNEL32.
    std::string Sha256Hex(const void* data, std::size_t size);
}
