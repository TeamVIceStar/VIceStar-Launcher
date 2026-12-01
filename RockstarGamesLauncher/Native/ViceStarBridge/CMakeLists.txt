cmake_minimum_required(VERSION 3.20)
project(ViceStarBridge CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# ---------------------------------------------------------------------------
# ViceStarBridge.dll
# ---------------------------------------------------------------------------
add_library(ViceStarBridge SHARED
    src/ViceStarBridge.cpp
)

target_include_directories(ViceStarBridge PRIVATE include)

# VICESTAR_EXPORTS tells the header to __declspec(dllexport)
target_compile_definitions(ViceStarBridge PRIVATE
    VICESTAR_EXPORTS
    _CRT_SECURE_NO_WARNINGS
)

target_link_libraries(ViceStarBridge PRIVATE
    winhttp   # WinHttpOpen / WinHttpConnect etc.
    psapi     # EnumProcessModules / GetModuleBaseNameW
)

# Always build Release-quality for the DLL (smaller, faster)
target_compile_options(ViceStarBridge PRIVATE
    $<$<CONFIG:Release>:/O2 /GL>
)
target_link_options(ViceStarBridge PRIVATE
    $<$<CONFIG:Release>:/LTCG>
)

# Output directory — place the DLL where the C# project can find it
set_target_properties(ViceStarBridge PROPERTIES
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}/runtime"
    LIBRARY_OUTPUT_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}/runtime"
    PDB_OUTPUT_DIRECTORY     "${CMAKE_CURRENT_SOURCE_DIR}/runtime"
)

# ---------------------------------------------------------------------------
# How to build
# ---------------------------------------------------------------------------
# From the ViceStarBridge\ folder:
#
#   cmake -B build -A x64
#   cmake --build build --config Release
#
# Output: ..\bin\ViceStarBridge.dll
# Copy ViceStarBridge.dll next to your C# executable before running.
