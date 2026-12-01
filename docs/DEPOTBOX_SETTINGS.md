# DepotBox key setting

The SecuroServ settings page has a DepotBox API row below Ryuu. It includes a masked key field, a link to `https://depotbox.lol/`, and a separate link to `https://depotbox.lol/api-docs`.

The field saves the key under the `depotboxApiKey` setting through `LauncherSettings.SetProtectedString`. The value is encrypted with Windows DPAPI for the current Windows user, matching the existing Hubcap and Ryuu settings. The UI reloads it through `GetProtectedString` and masks the value while editing.

This is currently key storage and settings UI only. The launcher does not send DepotBox API requests, retrieve manifests from DepotBox, or write DepotBox responses into Steam's depot cache or Lua packages. Do not treat the saved key as an active provider integration.
