# ============================================================================
# ViceStarPayload - Payload Library (ViceStarPayload.dll)
#
# Online/EOS bridge payload.
# Injected into -vscoreonline game processes by the main DLL.
# Hooks minimal EOS surface and self-propagates to child processes.
# ============================================================================

project(ViceStarPayload LANGUAGES CXX)

add_library(ViceStarPayload SHARED
    dllmain.cpp
    pch.cpp
    log/PayloadLog.cpp
    propagate/PayloadPropagator.cpp
    eos/EpicOnlineBridge.cpp
    util/RemoteDeploy.cpp
)

# ViceStarCore dir for core/Constants.h only (single tunable file; the payload
# links nothing from ViceStarCore).
target_include_directories(ViceStarPayload PRIVATE
    ${CMAKE_CURRENT_SOURCE_DIR}
    ${CMAKE_SOURCE_DIR}/ViceStarCore
    ${CMAKE_SOURCE_DIR}/common
)

# Enable Precompiled Headers
target_precompile_headers(ViceStarPayload PRIVATE
    $<$<COMPILE_LANGUAGE:CXX>:${CMAKE_SOURCE_DIR}/common/pch.h>
)

target_link_libraries(ViceStarPayload PRIVATE
    minhook
    Psapi
)

target_compile_definitions(ViceStarPayload PRIVATE
    WIN32_LEAN_AND_MEAN
    NOMINMAX
    _WIN32_WINNT=0x0A00
)

if(MSVC)
    target_compile_options(ViceStarPayload PRIVATE /utf-8 /EHsc)
endif()

set_target_properties(ViceStarPayload PROPERTIES
    OUTPUT_NAME "ViceStarPayload"
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/out"
    RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_BINARY_DIR}/out/Release"
)

# Embed the Windows version resource (version comes from the root project VERSION)
attach_version_resource(ViceStarPayload "ViceStarPayload" "ViceStarPayload.dll" "ViceStarDLL Online/EOS Payload")

vicestar_check_sources(ViceStarPayload)
vicestar_check_headers(ViceStarPayload)
vicestar_apply_quality(ViceStarPayload)
