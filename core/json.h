#pragma once
// Small strict JSON reader and writer. Input is treated as hostile: bounds, depth and UTF-8 are
// checked. Objects keep the order of their keys, numbers keep their text, so that a file can be
// written back without losing keys this version does not know.

#include <cstdint>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace Esl
{
    class Json
    {
    public:
        enum class Kind { Null, Bool, Number, String, Array, Object };

        static Json Bool(bool value);
        static Json Number(std::uint64_t value);
        static Json String(std::string_view value);
        static Json Array();
        static Json Object();

        bool IsString() const { return kind == Kind::String; }
        bool IsBool() const { return kind == Kind::Bool; }
        bool IsArray() const { return kind == Kind::Array; }
        bool IsObject() const { return kind == Kind::Object; }
        bool IsBool(bool value) const { return kind == Kind::Bool && boolean == value; }

        // Whole number from 0 to 2^64-1 without sign, fraction or exponent.
        bool ToUnsigned(std::uint64_t& out) const;

        const Json* Find(std::string_view key) const;           // nullptr if missing or not an object
        const std::string* FindString(std::string_view key) const; // nullptr if it is not a string
        Json& Set(std::string_view key, Json value);            // replaces or appends
        void Erase(std::string_view key);

        Kind kind = Kind::Null;
        bool boolean = false;
        std::string text;                                       // string value or number literal
        std::vector<Json> items;
        std::vector<std::pair<std::string, Json>> members;
    };

    // One JSON value, optional BOM. Of equal keys the last one wins, as in System.Text.Json.
    bool ParseJson(std::string_view text, Json& out);
    std::string WriteJson(const Json& value);                   // two spaces, LF, no BOM
    bool IsValidUtf8(std::string_view text);
}
