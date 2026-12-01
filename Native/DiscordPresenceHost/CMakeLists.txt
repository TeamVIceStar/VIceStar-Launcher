cmake_minimum_required(VERSION 3.20)
project(DiscordPresenceHost LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

if(DEFINED ENV{DISCORD_SOCIAL_SDK_ROOT} AND NOT "$ENV{DISCORD_SOCIAL_SDK_ROOT}" STREQUAL "")
  set(DISCORD_SDK_ROOT "$ENV{DISCORD_SOCIAL_SDK_ROOT}")
else()
  set(DISCORD_SDK_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/../../third_party/discord_social_sdk")
endif()

foreach(_sdk_file IN ITEMS
    "${DISCORD_SDK_ROOT}/include/discordpp.h"
    "${DISCORD_SDK_ROOT}/lib/release/discord_partner_sdk.lib"
    "${DISCORD_SDK_ROOT}/bin/release/discord_partner_sdk.dll")
  if(NOT EXISTS "${_sdk_file}")
    message(FATAL_ERROR
      "Discord Social SDK file is missing: ${_sdk_file}. Set DISCORD_SOCIAL_SDK_ROOT to a clean extracted SDK directory.")
  endif()
endforeach()

add_executable(DiscordPresenceHost main.cpp)
target_include_directories(DiscordPresenceHost PRIVATE "${DISCORD_SDK_ROOT}/include")
target_link_libraries(DiscordPresenceHost PRIVATE "${DISCORD_SDK_ROOT}/lib/release/discord_partner_sdk.lib")
set_target_properties(DiscordPresenceHost PROPERTIES
  RUNTIME_OUTPUT_DIRECTORY "${CMAKE_CURRENT_SOURCE_DIR}/runtime"
  RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_CURRENT_SOURCE_DIR}/runtime"
  RUNTIME_OUTPUT_DIRECTORY_DEBUG "${CMAKE_CURRENT_SOURCE_DIR}/runtime")

if(MSVC)
  target_compile_options(DiscordPresenceHost PRIVATE /W4 /permissive- /EHsc)
endif()

add_custom_command(TARGET DiscordPresenceHost POST_BUILD
  COMMAND ${CMAKE_COMMAND} -E copy_if_different
    "${DISCORD_SDK_ROOT}/bin/release/discord_partner_sdk.dll"
    "$<TARGET_FILE_DIR:DiscordPresenceHost>/discord_partner_sdk.dll")

