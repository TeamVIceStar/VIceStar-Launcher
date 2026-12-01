# ============================================================================
# ViceStarCore - Core Library (ViceStarCore.dll)
# Main hooking and logic core.
# ============================================================================

project(ViceStarCore LANGUAGES CXX)

add_library(ViceStarCore SHARED
    # Core
    core/dllmain.cpp
    core/BootSteps.cpp
    core/ViceStarCoreState.cpp
    core/Logger.cpp
    core/Settings.cpp
    core/Workers.cpp
    core/HookManager.cpp
    core/HookBootstrap.cpp
    core/AbiSentinel.cpp
    core/NetPacketAbi.cpp
    core/StructGuard.cpp
    core/SteamVersion.cpp
    core/SteamBetaNotice.cpp
    core/AppManifestOwner.cpp
    core/InstalledDepotRepair.cpp

    # Family
    family/FamilyLenders.cpp

    # Scripting
    scripting/ScriptEngine.cpp
    scripting/LuaSandbox.cpp
    scripting/LuaBindings.cpp
    scripting/LuaData.cpp
    scripting/DirWatch.cpp

    # Network
    network/RuntimeHttp.cpp
    network/ManifestFetch.cpp
    network/ManifestIndex.cpp
    network/DepotCachePublisher.cpp
    network/ManifestIdentity.cpp
    network/HubcapQuota.cpp
    network/EticketFetcher.cpp

    # Credentials
    security/ProviderCredentials.cpp
    security/HubcapKeyCheck.cpp
    credentials/CredentialStore.cpp
    credentials/Ticket.cpp
    credentials/SteamId.cpp
    credentials/HexCodec.cpp

    # Utils
    utils/Hasher.cpp
    utils/Memory.cpp
    utils/EnvReader.cpp
    utils/KeyValues.cpp
    utils/PatternEngine.cpp
    utils/PatternCache.cpp
    utils/PatternState.cpp
    utils/PatternStateParse.cpp
    utils/PatternSidecar.cpp
    utils/PatternResolver.cpp
    utils/PatternSource.cpp
    utils/PatternDownloader.cpp
    utils/SmartIdLog.cpp
    utils/IpcSpec.cpp
    utils/IpcSpecParse.cpp
    utils/GameNameResolver.cpp

    # Inject
    inject/ModuleAttach.cpp
    inject/SteamclientAttach.cpp
    inject/SteamuiAttach.cpp

    # Diagnostics
    diagnostics/StatusWriter.cpp

    # Hooks
    hooks/steamui/SteamUIStylePatch.cpp
    hooks/steamui/AppOverviewHooks.cpp
    hooks/steamui/AppRecheckPolicy.cpp
    hooks/steamclient/ViceStarOnlineHooks.cpp
    hooks/steamclient/OwnershipHooks.cpp
    hooks/steamclient/CallbackCopy.cpp
    hooks/steamclient/DepotHooks.cpp
    hooks/steamclient/DecryptionKeyHook.cpp
    hooks/steamclient/LicenseHooks.cpp
    hooks/license/LicenseManager.cpp
    hooks/ipc/IPCBus.cpp
    hooks/ipc/IpcReply.cpp
    hooks/ipc/CmdUser.cpp
    hooks/ipc/CmdUtils.cpp
    hooks/ipc/SteamCapture.cpp
    hooks/ipc/PipeWatch.cpp
    hooks/wire/PacketRouter.cpp
    hooks/wire/ServiceJobTracker.cpp
    hooks/wire/WireDiag.cpp
    hooks/wire/FrameOrigin.cpp
    hooks/wire/AchievementModule.cpp
    hooks/wire/AchievementBackup.cpp
    hooks/wire/AchievementUserState.cpp
    hooks/wire/AchievementStatsSchema.cpp
    hooks/wire/AchievementUi.cpp
    hooks/wire/DonorPool.cpp
    hooks/wire/DonorProbe.cpp
    hooks/wire/SchemaCache.cpp
    hooks/wire/GamesPlayedFormat.cpp
    hooks/wire/GamesPlayedRewriter.cpp
    hooks/wire/BackupIo.cpp
    hooks/wire/UserStatsSnapshot.cpp
    hooks/wire/SteamStatsCache.cpp
    hooks/wire/PlaytimeMirror.cpp
    hooks/wire/AccessTokenModule.cpp
    hooks/wire/EticketModule.cpp
    hooks/wire/GamesPlayedModule.cpp
    hooks/wire/PersonaInject.cpp
    hooks/wire/ManifestRestore.cpp
    hooks/wire/ManifestBridge.cpp
    hooks/wire/ProductInfoRequest.cpp
    hooks/wire/RichPresenceModule.cpp
    hooks/vscoreonline/OnlinePayload.cpp
    hooks/vscoreonline/PayloadAttest.cpp
    hooks/vscoreonline/PresenceSession.cpp
    hooks/vscoreonline/CreateProcessHooks.cpp

    # Precompiled header source
    pch.cpp
)

target_include_directories(ViceStarCore PRIVATE
    ${CMAKE_CURRENT_SOURCE_DIR}
    ${CMAKE_CURRENT_SOURCE_DIR}/..
    ${CMAKE_SOURCE_DIR}/common
)

# Enable Precompiled Headers
target_precompile_headers(ViceStarCore PRIVATE
    $<$<COMPILE_LANGUAGE:CXX>:${CMAKE_SOURCE_DIR}/common/pch.h>
)

target_link_libraries(ViceStarCore PRIVATE
    lua_static
    minhook
    tomlplusplus::tomlplusplus
    vicestar_proto   # steam_messages.pb.cc + protobuf-lite (PUBLIC)
    bcrypt
    winhttp
    shlwapi
    advapi32
    Psapi
    user32
)

target_compile_definitions(ViceStarCore PRIVATE
    WIN32_LEAN_AND_MEAN
    NOMINMAX
    _WIN32_WINNT=0x0A00
    AETHERCORE_RELEASE
)

if(MSVC)
    target_compile_options(ViceStarCore PRIVATE /bigobj /Zc:__cplusplus /utf-8 /EHsc)
endif()

set_target_properties(ViceStarCore PROPERTIES
    OUTPUT_NAME "ViceStarCore"
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/out"
    RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_BINARY_DIR}/out/Release"
)

# Embed the Windows version resource (version comes from the root project VERSION)
attach_version_resource(ViceStarCore "ViceStarCore" "ViceStarCore.dll" "ViceStarDLL Core")

vicestar_check_sources(ViceStarCore)
vicestar_check_headers(ViceStarCore)
vicestar_apply_quality(ViceStarCore)
