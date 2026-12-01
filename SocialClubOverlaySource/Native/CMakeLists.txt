cmake_minimum_required(VERSION 3.21)
project(ViceStarOverlayNative LANGUAGES C CXX)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

set(UIH_BUILD_EXAMPLE OFF CACHE BOOL "" FORCE)
set(UIH_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(UIH_STATIC_RUNTIME ON CACHE BOOL "" FORCE)
set(UIH_SOURCE_DIR ${CMAKE_CURRENT_SOURCE_DIR}/../../third_party/Universal-Dear-ImGui-Hook)
add_subdirectory(${UIH_SOURCE_DIR} ${CMAKE_CURRENT_BINARY_DIR}/uih)

add_library(ViceStarOverlayHook SHARED Hook.cpp)
target_compile_features(ViceStarOverlayHook PRIVATE cxx_std_17)
target_include_directories(ViceStarOverlayHook PRIVATE
    ${UIH_SOURCE_DIR}/third_party/imgui)
target_link_libraries(ViceStarOverlayHook PRIVATE uih::uih)
set_target_properties(ViceStarOverlayHook PROPERTIES OUTPUT_NAME "ViceStarOverlayHook")

add_executable(ViceStarOverlayInjector Injector.cpp)
target_compile_features(ViceStarOverlayInjector PRIVATE cxx_std_17)
target_link_libraries(ViceStarOverlayInjector PRIVATE psapi)
set_target_properties(ViceStarOverlayInjector PROPERTIES OUTPUT_NAME "ViceStarOverlayInjector")
