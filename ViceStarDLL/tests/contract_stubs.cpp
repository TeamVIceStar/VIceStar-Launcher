#include "pch.h"

#include "core/ViceStarCoreState.h"

// Test-seam state (tests/stubs/core/ViceStarCoreState.h): paths + settings are
// assigned per fixture. The hook/wire TUs under test read only these.
namespace vs {
TestCoreState g_state;
} // namespace vs

// Out-of-process collaborators: never exercised by the contract tests, only
// linked. Any call reaching them is a test bug.
namespace vs::hooks::LicenseManager {
void NotifyLicenseChanged() {}
} // namespace vs::hooks::LicenseManager

namespace vs::script {
void ParseFile(const std::string&) {}
} // namespace vs::script
