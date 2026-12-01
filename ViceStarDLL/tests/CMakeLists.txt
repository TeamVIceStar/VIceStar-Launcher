cmake_minimum_required(VERSION 3.20)
project(ViceStarUtilityTests LANGUAGES CXX)
set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
# Buildable both standalone (cmake -S tests) and as an add_subdirectory of the
# main project, where tomlplusplus was already fetched.
if(NOT TARGET tomlplusplus::tomlplusplus)
    include(FetchContent)
    FetchContent_Declare(tomlplusplus
        GIT_REPOSITORY https://github.com/marzer/tomlplusplus.git
        GIT_TAG v3.4.0 GIT_SHALLOW TRUE)
    FetchContent_MakeAvailable(tomlplusplus)
endif()
find_package(Threads REQUIRED)
enable_testing()
# Core unit suites, one translation unit per area (see core_unit/): each suite
# pulls only its own production headers.
add_executable(core_unit_tests
    core_unit/main.cpp
    core_unit/text.cpp
    core_unit/config.cpp
    core_unit/concurrency.cpp
    core_unit/registry.cpp
    core_unit/abi.cpp
    core_unit/wire.cpp
    core_unit/policy.cpp
    core_unit/acfowner.cpp
    core_unit/installeddepots.cpp
    core_unit/ownership.cpp
    core_unit/appoverview.cpp
    core_unit/depotplan.cpp
    core_unit/packageseed.cpp
    core_unit/recheck.cpp
    core_unit/achievement_state.cpp
    core_unit/achievement_bitfield.cpp
    core_unit/achievement_prefetch.cpp
    core_unit/achievement_schema.cpp
    core_unit/achievement_export.cpp
    core_unit/achievement_policy.cpp
    core_unit/family_banner.cpp
    core_unit/loginusers.cpp
    core_unit/steamuicss.cpp
    core_unit/steamuipatch.cpp
    core_unit/callbackcopy.cpp
    core_unit/memory.cpp
    core_unit/payloadattest.cpp
    core_unit/schema_cache.cpp
    core_unit/schema_transcription.cpp
    core_unit/donor_probe.cpp
    core_unit/hubcapkey.cpp
    core_unit/steamversion.cpp
    core_unit/patternstate.cpp
    stubs/Services.cpp
    stubs/AbiReporting.cpp
    ../ViceStarCore/core/Settings.cpp ../ViceStarCore/core/HookManager.cpp
    ../ViceStarCore/core/Workers.cpp
    ../ViceStarCore/core/SteamVersion.cpp
    ../ViceStarCore/hooks/steamui/SteamUIStylePatch.cpp
    ../ViceStarCore/hooks/steamui/AppRecheckPolicy.cpp
    ../ViceStarCore/hooks/wire/GamesPlayedFormat.cpp
    ../ViceStarCore/hooks/wire/AchievementUserState.cpp
    ../ViceStarCore/hooks/wire/AchievementStatsSchema.cpp
    ../ViceStarCore/hooks/wire/DonorPool.cpp
    ../ViceStarCore/hooks/wire/DonorProbe.cpp
    ../ViceStarCore/hooks/wire/SchemaCache.cpp
    ../ViceStarCore/utils/KeyValues.cpp
    ../ViceStarCore/network/ManifestIdentity.cpp
    ../ViceStarCore/hooks/ipc/IpcReply.cpp
    ../ViceStarCore/credentials/HexCodec.cpp
    ../ViceStarCore/utils/IpcSpecParse.cpp
    ../ViceStarCore/utils/PatternStateParse.cpp
    ../ViceStarCore/utils/PatternSidecar.cpp
    ../ViceStarCore/hooks/steamclient/CallbackCopy.cpp
    ../ViceStarCore/scripting/LuaData.cpp
    ../ViceStarCore/utils/Memory.cpp)
# The ABI modules keep their decision logic inline in the headers, so the
# cases "netpacket", "sentinel" and "structguard" test the real policy
# without linking the Windows glue (VirtualQuery, the PE walk, the logger).
# stubs/AbiReporting.cpp supplies the three reporting hooks those headers
# call; everything else they need is inline.
target_include_directories(core_unit_tests PRIVATE stubs ../ViceStarCore ../ViceStarPayload)
# Shared binary fixtures with the ViceStarDesk Rust tests (D4).
target_compile_definitions(core_unit_tests PRIVATE
    CONTRACT_FIXTURES_DIR="${CMAKE_CURRENT_SOURCE_DIR}/../../Tools/contract_fixtures/manifest")
target_link_libraries(core_unit_tests PRIVATE Threads::Threads tomlplusplus::tomlplusplus)
if(MSVC)
    target_compile_options(core_unit_tests PRIVATE /W4 /WX /permissive- /utf-8 /EHsc /external:anglebrackets /external:W0)
else()
    target_compile_options(core_unit_tests PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()
foreach(case strings paths policy worker budget settings registry workers netpacket sentinel structguard gamesplayed_format donorpool donorpool_learning donorpool_snapshot schema_cache schema_transcription schema_cache_restore donor_probe keyvalues vdftext jsonutil_escapes manifest_identity ipcreply snapshot_merge ttlcache hexcodec signature ipcspec jsonwriter manifest_contract schema_buckets workers_reap_slow workers_race acfowner installeddepots ownership loginusers steamuicss steamuipatch callbackcopy memory payloadattest productinfo_queue hubcap_key steam_beta overview depot_plan recheck achievement_state achievement_bitfield achievement_prefetch achievement_schema achievement_export achievement_policy family_banner pattern_state pattern_sidecar)
    add_test(NAME ${case} COMMAND core_unit_tests ${case})
endforeach()
# The wire-contract golden blobs assert the field numbers of the generated
# service messages, so that suite needs the real proto runtime. It is only
# linked when the parent build provides it: the standalone tests build has no
# protobuf and simply runs the rest.
if(TARGET vicestar_proto)
    target_sources(core_unit_tests PRIVATE core_unit/achievement_service.cpp)
    target_link_libraries(core_unit_tests PRIVATE vicestar_proto)
    target_compile_definitions(core_unit_tests PRIVATE AETHER_HAVE_PROTO=1)
    # The proto runtime ships headers that trip C4100 under /W4 /WX; treat its
    # tree as external so only our own warnings block (same trick Quality.cmake
    # applies to the production targets).
    if(MSVC)
        target_compile_options(core_unit_tests PRIVATE /external:anglebrackets /external:W0
            "/external:I${CMAKE_BINARY_DIR}/_deps" "/external:I${CMAKE_SOURCE_DIR}/proto/generated")
    endif()
    add_test(NAME achievement_service COMMAND core_unit_tests achievement_service)
endif()
add_test(NAME cmake_source_inventory COMMAND ${CMAKE_COMMAND}
    -DTEST_BINARY_DIR=${CMAKE_CURRENT_BINARY_DIR}/inventory-test
    -DCHECK_MODULE=${CMAKE_CURRENT_SOURCE_DIR}/../cmake/CheckSources.cmake
    -P ${CMAKE_CURRENT_SOURCE_DIR}/source_inventory_test.cmake)

# Real backup queue + real worker registry, with disk/Steam dependencies stubbed.
add_executable(backup_lifecycle_tests backup_lifecycle_tests.cpp
    ../ViceStarCore/hooks/wire/AchievementBackup.cpp ../ViceStarCore/core/Workers.cpp)
target_include_directories(backup_lifecycle_tests PRIVATE backup_stubs ../ViceStarCore)
target_link_libraries(backup_lifecycle_tests PRIVATE Threads::Threads)
if(MSVC)
    target_compile_options(backup_lifecycle_tests PRIVATE /W4 /WX /permissive- /utf-8 /EHsc /external:anglebrackets /external:W0)
else()
    target_compile_options(backup_lifecycle_tests PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()
foreach(case registry_first flush_first concurrent job_failure registration_refused idle_registry startup_scan)
    add_test(NAME backup_${case} COMMAND backup_lifecycle_tests ${case})
    set_tests_properties(backup_${case} PROPERTIES TIMEOUT 10)
endforeach()

set_tests_properties(workers workers_reap_slow workers_race PROPERTIES TIMEOUT 15)

# Wire-contract tests: real ManifestRestore/BackupIo/Settings/Workers/Logger/
# RuntimeHttp against temp-dir fixtures, with only out-of-process collaborators
# stubbed (LicenseManager, ScriptEngine). Covers the shared copy contract
# (rules 2/3/4), unique staging, size-verify errors, pin scan, the Lua HTTPS
# gate, logger output and the remote-inject exit-code check.
add_executable(wire_contract_tests wire_contract_tests.cpp contract_stubs.cpp
    ../ViceStarCore/hooks/wire/ManifestRestore.cpp
    ../ViceStarCore/hooks/wire/BackupIo.cpp
    ../ViceStarCore/core/Settings.cpp
    ../ViceStarCore/core/Workers.cpp
    ../ViceStarCore/core/Logger.cpp
    ../ViceStarCore/network/HubcapQuota.cpp
    ../ViceStarCore/network/ManifestFetch.cpp
    ../ViceStarCore/network/ManifestIndex.cpp
    ../ViceStarCore/network/DepotCachePublisher.cpp
    ../ViceStarCore/network/ManifestIdentity.cpp
    ../ViceStarCore/security/ProviderCredentials.cpp
    ../ViceStarCore/network/RuntimeHttp.cpp)
target_include_directories(wire_contract_tests PRIVATE stubs ../ViceStarCore)
target_link_libraries(wire_contract_tests PRIVATE Threads::Threads tomlplusplus::tomlplusplus)
if(MSVC)
    target_compile_options(wire_contract_tests PRIVATE /W4 /WX /permissive- /utf-8 /EHsc /external:anglebrackets /external:W0)
else()
    target_compile_options(wire_contract_tests PRIVATE -Wall -Wextra -Wpedantic -Werror)
endif()
foreach(case staging_unique size_verify backup_rules backup_concurrent_writers pin_scan http_gate logger_golden logger_line_carries_the_date logger_concurrent_burst logger_flush_drain quota_corrupt restore_roundtrip manifest_index_backup_hit unicode_paths remote_inject bridge_decide bridge_correlate bridge_bounded)
    add_test(NAME wire_${case} COMMAND wire_contract_tests ${case})
    set_tests_properties(wire_${case} PROPERTIES TIMEOUT 30)
endforeach()
