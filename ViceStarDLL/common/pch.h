#pragma once

// ============================================================================
// pch.h - Precompiled Header (Shared)
//
// This header is included by all projects to enable consistent precompiled
// header usage. It only includes stable, heavy headers that rarely change.
//
// Usage:
//   - Include this file as the first include in every .cpp file.
//   - CMake must be configured to use it as a precompiled header.
// ============================================================================

#include "framework.h"

// Add other stable heavy headers here as needed (e.g. <vector>, <string>, <memory>).

// Backwards-compatibility alias: the project namespace was renamed from 'ac' to 'vs'.
// The empty declaration ensures vs exists so the alias is valid; sub-namespaces
// (ac::vdf, ac::paths, ac::log, etc.) resolve as expected once their headers are included.
namespace vs {}
namespace ac = vs;
