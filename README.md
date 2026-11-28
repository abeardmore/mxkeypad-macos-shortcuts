<img src="src/package/metadata/Icon256x256.png" alt="Plugin icon" width="96">

# macOS Shortcuts for Logitech MX Keypad

Run a shortcut from your Mac’s Shortcuts library with a single keypad press. Pick a shortcut in Logi Options+ and assign it to any key. A brief mint pulse shows when the shortcut launches.

[**Download v1.2.2**](https://github.com/abeardmore/mxkeypad-macos-shortcuts/releases/tag/v1.2.2) · [End-user license agreement](EULA.txt)

## See it in Logi Options+

**Find the action** under **macOS Shortcuts → Shortcuts**.

![Run Shortcut action in the Logi Options+ action library](docs/images/run-shortcut-action.png)

**Assign it to a key** and choose a shortcut from the dropdown.

![MX Keypad with the Run Shortcut editor and a selected shortcut](docs/images/keypad-shortcut-picker.png)

## Install and assign a shortcut

1. Download `MacShortcuts_1_2_2.lplug4` from the release and double-click it.
2. In Logi Options+, open your MX Keypad and find **All Actions → Installed Plugins → macOS Shortcuts**.
3. Drag **Run Shortcut** onto a key, select a shortcut from the dropdown, and save.
4. Press the key to run it. Review and test the shortcut in Apple Shortcuts before assigning it.

Requires macOS, Logi Options+, and Logi Plugin Service 6.4 or later. Reopen the action editor to refresh the picker after creating a shortcut. If the plugin does not appear, restart Logi Plugin Service from Options+ settings.

## Privacy

The plugin reads shortcut names and identifiers locally to populate the picker. It uses Apple's Shortcuts command-line utility to run your selection. The plugin does not transmit the shortcut list.

## Build from source

With .NET 10 and Logitech's Plugin Tool installed:

```sh
dotnet build src/MacShortcutsPlugin.csproj -c Release
logiplugintool pack bin/Release MacShortcuts_1_2_2.lplug4
logiplugintool verify MacShortcuts_1_2_2.lplug4
```


