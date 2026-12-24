#pragma once
// File access of the core: whole files, atomic writes and lock files (CONTRACTS.md 5.1).

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <cstdint>
#include <string>
#include <string_view>
#include <vector>

namespace Esl
{
    constexpr std::size_t kMaxTextFile = 1u << 20;
    constexpr std::size_t kMaxBinaryFile = 256u << 20;

    // Failed: the file is there but cannot be read now, which says nothing about its content.
    enum class ReadResult { Ok, Missing, TooLarge, Failed };

    std::wstring Wide(std::string_view utf8);
    std::string Utf8(std::wstring_view wide);

    // A relative path with forward slashes below a folder.
    std::wstring Below(const std::wstring& folder, std::string_view relative);
    std::wstring_view FileName(std::wstring_view path);
    bool EqualsNoCase(std::wstring_view a, std::wstring_view b);

    bool FileExists(const std::wstring& path);
    bool FolderExists(const std::wstring& path);
    std::vector<std::wstring> SubFolders(const std::wstring& path);   // names, sorted
    bool MakeFolders(const std::wstring& path);
    bool CopyFolder(const std::wstring& from, const std::wstring& to);

    // Waits up to 100 ms for a program that holds the file without sharing.
    ReadResult ReadFileBytes(const std::wstring& path, std::string& out, std::size_t limit);
    // <file>.tmp, flush, replace. The old file stays if anything fails.
    bool WriteFileAtomic(const std::wstring& path, std::string_view text);
    // Copies a damaged file once to <file>.bad.
    void KeepDamaged(const std::wstring& path);

    // Holds <file>.lock while it lives. A lock that cannot be made counts as busy.
    class FileLock
    {
    public:
        FileLock(const std::wstring& path, DWORD waitMs);
        ~FileLock();
        FileLock(const FileLock&) = delete;
        FileLock& operator=(const FileLock&) = delete;
        bool Held() const { return m_handle != INVALID_HANDLE_VALUE; }

    private:
        HANDLE m_handle = INVALID_HANDLE_VALUE;
    };

    // True if somebody holds this lock file open without sharing.
    bool IsLockedByOther(const std::wstring& path);

    std::string NowUtc();   // 2026-12-24T10:41:21Z
}
