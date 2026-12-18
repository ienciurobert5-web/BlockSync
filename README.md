# BlockSync

BlockSync is a Windows companion application for [BlockHost](https://github.com/ienciurobert5-web/BlockHost) servers. It helps Minecraft clients install the mods required by a supported server, reducing the need to manage mod files manually.

## How it works

1. Install and run BlockSync on Windows.
2. Install **BlockSync Companion** on the Minecraft client and on the supported server.
3. Join a server configured to provide a BlockHost mod manifest.
4. BlockSync checks the client's mods against the server manifest and stages the required changes.
5. Close Minecraft when prompted so BlockSync can apply the changes safely, then launch the game again.

## Requirements

- Windows
- The BlockSync desktop application
- The BlockSync Companion mod installed on both the Minecraft client and server
- A supported Minecraft setup and a server configured with a BlockHost mod manifest

The desktop application and companion mod must be compatible with each other. Follow the release notes for version-specific requirements.

## Download

Download the latest Windows installer from the [GitHub Releases page](https://github.com/ienciurobert5-web/BlockSync/releases).

## Installation

1. Download the latest `BlockSync-Setup.exe` from Releases.
2. Run the installer and follow its instructions.
3. If selected during setup, BlockSync will start automatically when you sign in to Windows.
4. BlockSync runs in the system tray.

## BlockSync Companion

The companion mod connects Minecraft to the BlockSync desktop application and allows the client to receive synchronization information from supported servers.

Install the same compatible companion-mod version on both the client and server. See the companion mod's project page for loader and Minecraft-version support.

## Status

BlockSync is under active development. Features and compatibility may change between releases. Check the release notes before updating.

## Support

If you find a bug, please open an issue in this repository and include:
- BlockSync application version
- Minecraft version and mod loader
- BlockSync Companion version
- A description of what happened and any relevant error messages

Do not include passwords, access tokens, or other private information in issue reports.

## Related projects

- [BlockHost](https://github.com/ienciurobert5-web/BlockHost) — Windows desktop application for creating and managing Minecraft servers.
- [BlockSync](https://github.com/ienciurobert5-web/BlockSync) — companion application for synchronizing Minecraft client mods with supported servers.
