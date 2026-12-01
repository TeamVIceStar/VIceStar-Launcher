#pragma once

#include <optional>
#include <string>

namespace vs::security {

// Reads the provider credential file written by ViceStarDesk and decrypts it
// with the same Windows DPAPI CurrentUser scope. No credential is persisted by
// ViceStarCore and the returned value must never be logged.
std::optional<std::string> ReadHubcapApiKey();

} // namespace vs::security
