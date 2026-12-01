#pragma once

// IClientUtils IPC handlers: GetAppID (restore the real app id for ViceStarOnline
// games masked as 480) and GetAPICallResult (inject k_EResultOK for a pending
// encrypted-app-ticket request).
namespace vs::hooks::CmdUtils {

void Register();

} // namespace vs::hooks::CmdUtils
