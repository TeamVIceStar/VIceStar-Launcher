# Navbar pages

The top bar and page routing are in `DrawNav`, `DrawNavPage`, and `OnMouseClick` in `Program.cs`. `activeNav` is indexed as:

| Index | Page | Content |
|---:|---|---|
| 0 | Home | `DrawHome`, driven by per-game `Games/<ID>/home.json` |
| 1 | Accomplishments | PortWatch community status board |
| 2 | Monitor | Process and graphics metrics from `MonitorService` |
| 3 | Logs | Overlay console and file actions |

The Monitor page samples only while it is visible. `MonitorSource/sysmon.rs` is the Rust implementation supplied with the monitor source; the overlay builds it as `Native/x64/vicestar_sysmon.dll` and `Native/x86/vicestar_sysmon.dll`. The native game hook increments a shared frame counter, which supplies FPS and frame time. D3DKMT queries GPU memory for the target game process. If a Windows counter is unavailable, the UI displays an em dash.

Opening the overlay draws the navbar immediately and slides the selected content down under it. `openAnimation` advances by no more than one render interval per tick, and the transition remains active until at least seven animation frames have been published. This prevents a UI/render hitch from jumping straight to the finished page. Insert opens/closes the overlay; Escape closes it globally while it is visible.
