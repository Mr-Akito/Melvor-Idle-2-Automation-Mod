#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <wchar.h>
#include <stdint.h>
#include <stdio.h>

void* avrt_procs[20] = { 0 };

static const char* const kAvrtExportNames[20] = {
    "AvCreateTaskIndex",
    "AvQuerySystemResponsiveness",
    "AvQueryTaskIndexValue",
    "AvRevertMmThreadCharacteristics",
    "AvRtCreateThreadOrderingGroup",
    "AvRtCreateThreadOrderingGroupExA",
    "AvRtCreateThreadOrderingGroupExW",
    "AvRtDeleteThreadOrderingGroup",
    "AvRtJoinThreadOrderingGroup",
    "AvRtLeaveThreadOrderingGroup",
    "AvRtWaitOnThreadOrderingGroup",
    "AvSetMmMaxThreadCharacteristicsA",
    "AvSetMmMaxThreadCharacteristicsW",
    "AvSetMmThreadCharacteristicsA",
    "AvSetMmThreadCharacteristicsW",
    "AvSetMmThreadPriority",
    "AvSetMultimediaMode",
    "AvTaskIndexYield",
    "AvTaskIndexYieldCancel",
    "AvThreadOpenTaskIndex"
};

static INIT_ONCE g_avrtInitOnce = INIT_ONCE_STATIC_INIT;
static HMODULE g_realAvrt = NULL;
static HMODULE g_selfModule = NULL;

static BOOL CALLBACK LoadRealAvrtCallback(PINIT_ONCE InitOnce, PVOID Parameter, PVOID* Context) {
    (void)InitOnce;
    (void)Parameter;
    (void)Context;

    wchar_t sysDir[MAX_PATH];
    UINT len = GetSystemDirectoryW(sysDir, MAX_PATH);
    if (len == 0 || len >= MAX_PATH - 10) {
        return FALSE;
    }

    wchar_t fullPath[MAX_PATH];
    wcscpy_s(fullPath, MAX_PATH, sysDir);
    wcscat_s(fullPath, MAX_PATH, L"\\avrt.dll");

    g_realAvrt = LoadLibraryW(fullPath);
    if (!g_realAvrt) {
        return FALSE;
    }

    for (int i = 0; i < 20; ++i) {
        avrt_procs[i] = (void*)GetProcAddress(g_realAvrt, kAvrtExportNames[i]);
    }
    return TRUE;
}

void ensure_avrt_loaded(void) {
    InitOnceExecuteOnce(&g_avrtInitOnce, LoadRealAvrtCallback, NULL, NULL);
}

typedef void* hostfxr_handle;
typedef int (__cdecl *hostfxr_initialize_for_runtime_config_fn)(
    const wchar_t* runtime_config_path,
    const void* parameters,
    hostfxr_handle* host_context_handle);
typedef int (__cdecl *hostfxr_get_runtime_delegate_fn)(
    hostfxr_handle host_context_handle,
    int type,
    void** delegate);
typedef int (__cdecl *hostfxr_close_fn)(hostfxr_handle host_context_handle);
typedef int (__cdecl *load_assembly_and_get_function_pointer_fn)(
    const wchar_t* assembly_path,
    const wchar_t* type_name,
    const wchar_t* method_name,
    const wchar_t* delegate_type_name,
    void* reserved,
    void** delegate);
typedef int (__cdecl *native_entry_fn)(void* arg, int arg_size);

static void WriteLoaderLog(const wchar_t* logPath, const char* msg) {
    FILE* f = NULL;
    if (_wfopen_s(&f, logPath, L"a") == 0 && f != NULL) {
        fprintf(f, "%s\n", msg);
        fclose(f);
    }
}

static DWORD WINAPI ModLoaderThread(LPVOID lpParam) {
    (void)lpParam;

    wchar_t noModsBuf[16];
    DWORD noModsLen = GetEnvironmentVariableW(L"MELVOR2_NO_MODS", noModsBuf, 16);
    if (noModsLen > 0 && wcscmp(noModsBuf, L"1") == 0) {
        return 0;
    }

    wchar_t baseDir[MAX_PATH * 2];
    DWORD pathLen = GetModuleFileNameW(g_selfModule, baseDir, MAX_PATH * 2);
    if (pathLen == 0 || pathLen >= MAX_PATH * 2) {
        return 0;
    }
    wchar_t* lastSlash = wcsrchr(baseDir, L'\\');
    if (!lastSlash) lastSlash = wcsrchr(baseDir, L'/');
    if (!lastSlash) return 0;
    *(lastSlash + 1) = L'\0';

    wchar_t logPath[MAX_PATH * 2];
    wchar_t modPath[MAX_PATH * 2];
    wchar_t runtimeCfgPath[MAX_PATH * 2];

    swprintf_s(logPath, MAX_PATH * 2, L"%lsMelvor2Mods\\loader.log", baseDir);
    swprintf_s(modPath, MAX_PATH * 2, L"%lsMelvor2Mods\\Melvor2MultiSkillMod.dll", baseDir);
    swprintf_s(runtimeCfgPath, MAX_PATH * 2, L"%lsMelvor2Mods\\Melvor2MultiSkillMod.runtimeconfig.json", baseDir);

    FILE* fInit = NULL;
    if (_wfopen_s(&fInit, logPath, L"w") == 0 && fInit != NULL) {
        fprintf(fInit, "avrt proxy ModLoaderThread started\n");
        fclose(fInit);
    }

    if (GetFileAttributesW(modPath) == INVALID_FILE_ATTRIBUTES) {
        WriteLoaderLog(logPath, "modPath missing; aborting");
        return 0;
    }
    if (GetFileAttributesW(runtimeCfgPath) == INVALID_FILE_ATTRIBUTES) {
        WriteLoaderLog(logPath, "runtimeconfig missing; aborting");
        return 0;
    }

    HMODULE hHostfxr = NULL;
    for (int i = 0; i < 1200; ++i) {
        hHostfxr = GetModuleHandleW(L"hostfxr.dll");
        HMODULE hCoreClr = GetModuleHandleW(L"coreclr.dll");
        HMODULE hGame = GetModuleHandleW(L"GamesByMalcs.Melvor2.dll");
        if (hHostfxr && hCoreClr && hGame) {
            break;
        }
        Sleep(25);
    }

    if (!hHostfxr || !GetModuleHandleW(L"coreclr.dll")) {
        WriteLoaderLog(logPath, "Timed out waiting for hostfxr/coreclr/game assembly");
        return 0;
    }

    // Give GodotPlugins.Game.Main.InitializeFromGameProject a moment to finish setup
    Sleep(150);

    hostfxr_initialize_for_runtime_config_fn init_fn =
        (hostfxr_initialize_for_runtime_config_fn)(void*)GetProcAddress(hHostfxr, "hostfxr_initialize_for_runtime_config");
    hostfxr_get_runtime_delegate_fn get_del_fn =
        (hostfxr_get_runtime_delegate_fn)(void*)GetProcAddress(hHostfxr, "hostfxr_get_runtime_delegate");
    hostfxr_close_fn close_fn =
        (hostfxr_close_fn)(void*)GetProcAddress(hHostfxr, "hostfxr_close");

    if (!init_fn || !get_del_fn || !close_fn) {
        WriteLoaderLog(logPath, "Missing hostfxr exports");
        return 0;
    }

    hostfxr_handle cxt = NULL;
    int rc = init_fn(runtimeCfgPath, NULL, &cxt);
    char buf[256];
    snprintf(buf, sizeof(buf), "hostfxr_initialize_for_runtime_config rc=0x%08X cxt=%p", (unsigned int)rc, cxt);
    WriteLoaderLog(logPath, buf);
    if (rc < 0 || !cxt) {
        if (cxt) close_fn(cxt);
        return 0;
    }

    load_assembly_and_get_function_pointer_fn load_fn = NULL;
    // hdt_load_assembly_and_get_function_pointer == 5
    rc = get_del_fn(cxt, 5, (void**)&load_fn);
    snprintf(buf, sizeof(buf), "hostfxr_get_runtime_delegate rc=0x%08X load_fn=%p", (unsigned int)rc, (void*)load_fn);
    WriteLoaderLog(logPath, buf);
    close_fn(cxt);

    if (rc < 0 || !load_fn) {
        return 0;
    }

    native_entry_fn entry_fn = NULL;
    const wchar_t* unmanagedCallersOnly = (const wchar_t*)(intptr_t)-1;
    rc = load_fn(
        modPath,
        L"StartupHook, Melvor2MultiSkillMod",
        L"NativeEntry",
        unmanagedCallersOnly,
        NULL,
        (void**)&entry_fn);

    snprintf(buf, sizeof(buf), "load_assembly_and_get_function_pointer rc=0x%08X entry_fn=%p", (unsigned int)rc, (void*)entry_fn);
    WriteLoaderLog(logPath, buf);

    if (rc == 0 && entry_fn) {
        int entryRc = entry_fn(NULL, 0);
        snprintf(buf, sizeof(buf), "NativeEntry returned %d", entryRc);
        WriteLoaderLog(logPath, buf);
    }

    return 0;
}

BOOL WINAPI DllMain(HINSTANCE hinstDLL, DWORD fdwReason, LPVOID lpvReserved) {
    (void)lpvReserved;
    if (fdwReason == DLL_PROCESS_ATTACH) {
        g_selfModule = hinstDLL;
        DisableThreadLibraryCalls(hinstDLL);
        HANDLE hThread = CreateThread(NULL, 0, ModLoaderThread, NULL, 0, NULL);
        if (hThread) {
            CloseHandle(hThread);
        }
    }
    return TRUE;
}
