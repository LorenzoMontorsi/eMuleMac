# eMule for Mac

An eMule-style client for macOS (Intel and Apple Silicon). The window is laid out like eMule's, so it feels familiar if you used eMule on Windows: open it, connect, search, download.

This is an unofficial project. It is not made by or affiliated with the eMule or aMule teams.

It is built from two parts:

- **The aMule core (`amuled`)**, compiled from aMule with no GUI. It handles the eD2k and Kad networks.
- **A new user interface** written in C# with Avalonia and compiled with NativeAOT. It talks to the core over aMule's External Connection (EC) protocol, using a small client library in `app/src/EMule.Ec`.

The app starts the core when it opens and shuts it down cleanly when you quit, so part files are saved. `amulegui` and `amuleweb` are not used.

## Install

Download one of these from the [latest release](../../releases/latest):

- **`eMule-<version>-universal.pkg`** installs `eMule.app` in `/Applications`.
- **`eMule-<version>-universal.zip`** contains `eMule.app`, which you can put anywhere.

The app is ad-hoc signed, not notarized. On another Mac, the first time, right-click the pkg (or the app) and choose **Open**. If macOS still blocks it, allow it in **System Settings → Privacy & Security**.

## The window

The toolbar at the top works like eMule's:

| Button | What it shows |
| --- | --- |
| **Connetti** | Connects to eD2k and Kad. The globe turns yellow while connecting ("Annulla") and green once connected ("Disconnetti"). |
| **Kad** | Contact graph, Kad status, bootstrap from an IP and port, and `nodes.dat` from a URL. |
| **Server** | The server list (double-click to connect), adding a server, updating `server.met` from a URL, "Mie info", and the server info and log. |
| **Trasferimenti** | Downloads with eMule's columns and coloured progress bar, and the uploads below. |
| **Cerca** | Search parameters (name, type, method, size, availability, extension), one tab per search, and the direct eD2K link box. |
| **File condivisi** | Shared files by folder, with priority and per-file request and transfer statistics. |
| **Statistiche** | aMule's full statistics tree in Italian, and the download, upload and connections graphs. |
| **Opzioni** | Nick, speed limits, ports, UPnP, networks and shared folders. |

The status bar shows the last log message, users and files (eD2k, with Kad in brackets), upload and download speed (with overhead in brackets), and the eD2K and Kad status.

Right-click (or two-finger click) the lists for eMule's context menus: priority, cancel, stop, pause, resume, open, copy eD2K link. Several rows can be selected at once. In the download list, Delete cancels the selected files after asking.

The progress bar uses eMule's colours:

- black: what you already have
- blue: parts other sources have
- red: parts nobody has
- yellow: the part being received
- green line on top: percent done

The parts are shown as a single block from the left, not where they really are in the file.

Not available, because the aMule core does not offer them over EC:

- Messages and IRC.
- The full upload queue (only its length) and the list of Kad contacts (only their number).
- Static servers and per-server priority.

## Where things are kept

- Finished files go to `~/Downloads/eMule`.
- Settings, temp files and the core's log are in `~/Library/Application Support/eMuleMac`.
## High ID and UPnP

The core is built with UPnP (libupnp). When it starts, it asks the router to forward TCP 4662, UDP 4672 and UDP 4665 to this Mac, and removes those forwards when you quit. That is what gives you a **High ID** and Kad without "firewalled". You can turn it off in **Opzioni → Connessione → UPnP**; the change applies the next time eMule starts.

If you still get a **Low ID**:

- **UPnP is off on the router.** Turn it on, or forward the ports above to this Mac by hand.
- **There are two routers in a row (double NAT)**, for example a mesh system behind the ISP's box. UPnP only opens the ports on the router the Mac is connected to. Either put the second router in access-point (bridge) mode, or, on the ISP's box, forward the ports (or set the DMZ) to the second router's WAN address.
- **Your ISP uses CGNAT** (the router's WAN address starts with 100.64–100.127). Port forwarding cannot work there. Ask the ISP for a public IPv4 address, or route the core through a VPN or VPS that forwards the ports.

## Building

You need Xcode Command Line Tools and the .NET 11 SDK.

```sh
git clone --recursive https://github.com/LorenzoMontorsi/eMuleMac.git
cd eMuleMac
scripts/fetch-sources.sh      # Boost, Crypto++, wxWidgets, libupnp, CMake, Ninja (checksums verified)
scripts/build-app.sh          # deps + amuled (x86_64, arm64) + UI (NativeAOT) -> dist/eMule.app (Universal) + zip
packaging/build-pkg.sh        # dist/eMule.app -> dist/eMule-<version>-universal.pkg
```

`scripts/build-app.sh` runs these steps:

- `scripts/build-deps.sh <arch>`: Boost headers, Crypto++ 8.9.0, wxWidgets 3.2.12 (base and net only) and libupnp 1.14.31, built as static libraries.
- `scripts/build-amule.sh <arch>`: `amuled` alone, from the `amule-src` submodule, built with CMake and Ninja. arm64 is cross-compiled.
- `dotnet publish -r osx-x64|osx-arm64 -p:PublishAot=true`: the UI.
- `lipo` merges the two architectures into a single bundle.

Set `SKIP_BUILD=1` to only reassemble the bundle from what is already built.

The statistics tree is translated with aMule's own `po/it.po`, embedded in the app at build time.

## Licence

GPL-2.0-or-later (see `COPYING`).

- aMule is GPL-2.0-or-later.
- This app bundles and launches it unmodified, so the app and the bundle as a whole are distributed under the GPL.
- The toolbar icons were drawn for this project.
