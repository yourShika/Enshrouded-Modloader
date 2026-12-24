#include "json.h"

#include <cstdlib>
#include <map>

namespace Esl
{
    namespace
    {
        constexpr int kMaxDepth = 64;

        // Length of the valid UTF-8 sequence at the start of text, 0 if there is none.
        std::size_t SequenceLength(std::string_view text)
        {
            const auto byte = [&](std::size_t i) { return static_cast<unsigned char>(text[i]); };
            const unsigned char lead = byte(0);
            if (lead < 0x80)
                return 1;
            const std::size_t length = lead >= 0xF0 ? 4 : lead >= 0xE0 ? 3 : 2;
            if (lead < 0xC2 || lead > 0xF4 || text.size() < length)
                return 0;
            for (std::size_t i = 1; i < length; ++i)
                if ((byte(i) & 0xC0) != 0x80)
                    return 0;
            const bool overlong = (lead == 0xE0 && byte(1) < 0xA0) || (lead == 0xF0 && byte(1) < 0x90);
            const bool outside = (lead == 0xED && byte(1) > 0x9F) || (lead == 0xF4 && byte(1) > 0x8F);
            return overlong || outside ? 0 : length;
        }

        void AppendCodePoint(std::string& out, std::uint32_t code)
        {
            if (code < 0x80)
            {
                out += static_cast<char>(code);
            }
            else if (code < 0x800)
            {
                out += static_cast<char>(0xC0 | (code >> 6));
                out += static_cast<char>(0x80 | (code & 0x3F));
            }
            else if (code < 0x10000)
            {
                out += static_cast<char>(0xE0 | (code >> 12));
                out += static_cast<char>(0x80 | ((code >> 6) & 0x3F));
                out += static_cast<char>(0x80 | (code & 0x3F));
            }
            else
            {
                out += static_cast<char>(0xF0 | (code >> 18));
                out += static_cast<char>(0x80 | ((code >> 12) & 0x3F));
                out += static_cast<char>(0x80 | ((code >> 6) & 0x3F));
                out += static_cast<char>(0x80 | (code & 0x3F));
            }
        }

        class Parser
        {
        public:
            explicit Parser(std::string_view text) : m_text(text) {}

            bool Document(Json& out)
            {
                if (m_text.substr(0, 3) == "\xEF\xBB\xBF")
                    m_pos = 3;
                if (!Value(out, 0))
                    return false;
                SkipSpace();
                return m_pos == m_text.size();
            }

        private:
            bool AtEnd() const { return m_pos >= m_text.size(); }
            char Peek() const { return AtEnd() ? '\0' : m_text[m_pos]; }

            bool Take(char c)
            {
                if (AtEnd() || m_text[m_pos] != c)
                    return false;
                ++m_pos;
                return true;
            }

            void SkipSpace()
            {
                while (!AtEnd() && (Peek() == ' ' || Peek() == '\t' || Peek() == '\r' || Peek() == '\n'))
                    ++m_pos;
            }

            bool Literal(std::string_view word)
            {
                if (m_text.substr(m_pos, word.size()) != word)
                    return false;
                m_pos += word.size();
                return true;
            }

            bool Value(Json& out, int depth)
            {
                if (depth > kMaxDepth)
                    return false;
                SkipSpace();
                switch (Peek())
                {
                case '{': return Object(out, depth);
                case '[': return Array(out, depth);
                case '"': out.kind = Json::Kind::String; return String(out.text);
                case 't': out = Json::Bool(true); return Literal("true");
                case 'f': out = Json::Bool(false); return Literal("false");
                case 'n': out = Json(); return Literal("null");
                default: return Number(out);
                }
            }

            bool Object(Json& out, int depth)
            {
                out.kind = Json::Kind::Object;
                ++m_pos;
                SkipSpace();
                if (Take('}'))
                    return true;
                std::map<std::string, std::size_t> places;   // a search through all earlier keys would take seconds in a huge file
                do
                {
                    SkipSpace();
                    std::string key;
                    if (Peek() != '"' || !String(key))
                        return false;
                    SkipSpace();
                    Json value;
                    if (!Take(':') || !Value(value, depth + 1))
                        return false;
                    if (const auto [place, isNew] = places.emplace(key, out.members.size()); isNew)
                        out.members.emplace_back(std::move(key), std::move(value));
                    else
                        out.members[place->second].second = std::move(value);
                    SkipSpace();
                } while (Take(','));
                return Take('}');
            }

            bool Array(Json& out, int depth)
            {
                out.kind = Json::Kind::Array;
                ++m_pos;
                SkipSpace();
                if (Take(']'))
                    return true;
                do
                {
                    out.items.emplace_back();
                    if (!Value(out.items.back(), depth + 1))
                        return false;
                    SkipSpace();
                } while (Take(','));
                return Take(']');
            }

            bool Digits()
            {
                const std::size_t start = m_pos;
                while (Peek() >= '0' && Peek() <= '9')
                    ++m_pos;
                return m_pos != start;
            }

            bool Number(Json& out)
            {
                const std::size_t start = m_pos;
                Take('-');
                if (!Take('0') && !Digits())
                    return false;
                if (Take('.') && !Digits())
                    return false;
                if (Take('e') || Take('E'))
                {
                    if (!Take('+'))
                        Take('-');
                    if (!Digits())
                        return false;
                }
                out.kind = Json::Kind::Number;
                out.text = m_text.substr(start, m_pos - start);
                return true;
            }

            bool Hex4(std::uint32_t& out)
            {
                out = 0;
                for (int i = 0; i < 4; ++i, ++m_pos)
                {
                    const char c = Peek();
                    const int digit = c >= '0' && c <= '9' ? c - '0'
                        : c >= 'a' && c <= 'f' ? c - 'a' + 10
                        : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
                    if (digit < 0)
                        return false;
                    out = out * 16 + static_cast<std::uint32_t>(digit);
                }
                return true;
            }

            bool Escape(std::string& out)
            {
                const char c = Peek();
                ++m_pos;
                switch (c)
                {
                case '"': case '\\': case '/': out += c; return true;
                case 'b': out += '\b'; return true;
                case 'f': out += '\f'; return true;
                case 'n': out += '\n'; return true;
                case 'r': out += '\r'; return true;
                case 't': out += '\t'; return true;
                case 'u': break;
                default: return false;
                }
                std::uint32_t code = 0;
                if (!Hex4(code) || (code >= 0xDC00 && code <= 0xDFFF))
                    return false;
                if (code >= 0xD800 && code <= 0xDBFF)
                {
                    std::uint32_t low = 0;
                    if (!Take('\\') || !Take('u') || !Hex4(low) || low < 0xDC00 || low > 0xDFFF)
                        return false;
                    code = 0x10000 + ((code - 0xD800) << 10) + (low - 0xDC00);
                }
                AppendCodePoint(out, code);
                return true;
            }

            bool String(std::string& out)
            {
                out.clear();
                ++m_pos;
                while (!AtEnd())
                {
                    if (Take('"'))
                        return true;
                    if (Take('\\'))
                    {
                        if (!Escape(out))
                            return false;
                        continue;
                    }
                    const std::size_t length = SequenceLength(m_text.substr(m_pos));
                    if (length == 0 || static_cast<unsigned char>(Peek()) < 0x20)
                        return false;
                    out += m_text.substr(m_pos, length);
                    m_pos += length;
                }
                return false;
            }

            std::string_view m_text;
            std::size_t m_pos = 0;
        };

        void WriteString(std::string& out, std::string_view text)
        {
            static const char hex[] = "0123456789abcdef";
            out += '"';
            for (const char c : text)
            {
                switch (c)
                {
                case '"': out += "\\\""; break;
                case '\\': out += "\\\\"; break;
                case '\n': out += "\\n"; break;
                case '\r': out += "\\r"; break;
                case '\t': out += "\\t"; break;
                default:
                    if (static_cast<unsigned char>(c) < 0x20)
                    {
                        out += "\\u00";
                        out += hex[(c >> 4) & 0xF];
                        out += hex[c & 0xF];
                    }
                    else
                    {
                        out += c;
                    }
                }
            }
            out += '"';
        }

        void WriteValue(std::string& out, const Json& value, std::size_t depth)
        {
            const auto newLine = [&](std::size_t level) { out += '\n'; out.append(level * 2, ' '); };
            switch (value.kind)
            {
            case Json::Kind::Null: out += "null"; break;
            case Json::Kind::Bool: out += value.boolean ? "true" : "false"; break;
            case Json::Kind::Number: out += value.text; break;
            case Json::Kind::String: WriteString(out, value.text); break;
            case Json::Kind::Array:
                out += '[';
                for (std::size_t i = 0; i < value.items.size(); ++i)
                {
                    if (i != 0)
                        out += ',';
                    newLine(depth + 1);
                    WriteValue(out, value.items[i], depth + 1);
                }
                if (!value.items.empty())
                    newLine(depth);
                out += ']';
                break;
            case Json::Kind::Object:
                out += '{';
                for (std::size_t i = 0; i < value.members.size(); ++i)
                {
                    if (i != 0)
                        out += ',';
                    newLine(depth + 1);
                    WriteString(out, value.members[i].first);
                    out += ": ";
                    WriteValue(out, value.members[i].second, depth + 1);
                }
                if (!value.members.empty())
                    newLine(depth);
                out += '}';
                break;
            }
        }
    }

    Json Json::Bool(bool value)
    {
        Json json;
        json.kind = Kind::Bool;
        json.boolean = value;
        return json;
    }

    Json Json::Number(std::uint64_t value)
    {
        Json json;
        json.kind = Kind::Number;
        json.text = std::to_string(value);
        return json;
    }

    Json Json::String(std::string_view value)
    {
        Json json;
        json.kind = Kind::String;
        json.text = value;
        return json;
    }

    Json Json::Array()
    {
        Json json;
        json.kind = Kind::Array;
        return json;
    }

    Json Json::Object()
    {
        Json json;
        json.kind = Kind::Object;
        return json;
    }

    bool Json::ToUnsigned(std::uint64_t& out) const
    {
        if (kind != Kind::Number || text.find_first_not_of("0123456789") != std::string::npos)
            return false;
        errno = 0;
        out = std::strtoull(text.c_str(), nullptr, 10);
        return errno == 0;
    }

    const Json* Json::Find(std::string_view key) const
    {
        for (const auto& member : members)
            if (member.first == key)
                return &member.second;
        return nullptr;
    }

    const std::string* Json::FindString(std::string_view key) const
    {
        const Json* value = Find(key);
        return value != nullptr && value->IsString() ? &value->text : nullptr;
    }

    Json& Json::Set(std::string_view key, Json value)
    {
        for (auto& member : members)
            if (member.first == key)
                return member.second = std::move(value);
        members.emplace_back(std::string(key), std::move(value));
        return members.back().second;
    }

    void Json::Erase(std::string_view key)
    {
        for (auto it = members.begin(); it != members.end(); ++it)
        {
            if (it->first == key)
            {
                members.erase(it);
                return;
            }
        }
    }

    bool ParseJson(std::string_view text, Json& out)
    {
        out = Json();
        return Parser(text).Document(out);
    }

    std::string WriteJson(const Json& value)
    {
        std::string out;
        WriteValue(out, value, 0);
        out += '\n';
        return out;
    }

    bool IsValidUtf8(std::string_view text)
    {
        while (!text.empty())
        {
            const std::size_t length = SequenceLength(text);
            if (length == 0)
                return false;
            text.remove_prefix(length);
        }
        return true;
    }
}
