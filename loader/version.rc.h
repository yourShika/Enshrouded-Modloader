// Version resource of the three DLLs. Each .rc file defines ESL_FILE, ESL_NAME and ESL_TEXT first.
#include <winver.h>
#define ESL_STRING2(x) #x
#define ESL_STRING(x) ESL_STRING2(x)

VS_VERSION_INFO VERSIONINFO
FILEVERSION ESL_VERSION_COMMAS
PRODUCTVERSION ESL_VERSION_COMMAS
FILEFLAGSMASK VS_FFI_FILEFLAGSMASK
FILEFLAGS 0
FILEOS VOS_NT_WINDOWS32
FILETYPE VFT_DLL
FILESUBTYPE 0
BEGIN
    BLOCK "StringFileInfo"
    BEGIN
        BLOCK "040904b0"
        BEGIN
            VALUE "CompanyName", "yourShika"
            VALUE "FileDescription", ESL_TEXT
            VALUE "FileVersion", ESL_STRING(ESL_VERSION_TEXT)
            VALUE "InternalName", ESL_NAME
            VALUE "LegalCopyright", "MIT License, (c) 2026 yourShika"
            VALUE "OriginalFilename", ESL_FILE
            VALUE "ProductName", "Enshrouded Modloader"
            VALUE "ProductVersion", ESL_STRING(ESL_VERSION_TEXT)
        END
    END
    BLOCK "VarFileInfo"
    BEGIN
        VALUE "Translation", 0x409, 1200
    END
END
