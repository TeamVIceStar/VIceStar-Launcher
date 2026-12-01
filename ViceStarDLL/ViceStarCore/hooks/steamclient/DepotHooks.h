#pragma once

#include "framework.h"

namespace vs::hooks {

// Registers depot hooks on the diverted steamclient: LoadDepotDecryptionKey
// (inject configured keys) and BuildDepotDependency (apply manifest overrides).
void RegisterDepotHooks(HMODULE steamclient);

} // namespace vs::hooks
