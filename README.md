# Dualcast

A Windows 11 tray app that shares your AirPods between your iPhone and your PC, and can play **both at once**.

**Based on [PodPC](https://github.com/jallkay/PodPC) by jallkay (MIT).** Most of the code is theirs. Dualcast adds Hear both
and a simpler card, and takes out the update check.

<p align="center"><img src="docs/card.png" width="420" alt="The Dualcast card: battery for each AirPod and the case, noise control, This PC and Sam's iPhone, the Hear both switch, and a button to send the AirPods back"></p>

## What it does

- **Hear both:** the iPhone and the PC in your AirPods at the same time, or one AirPod each.
- **Switches by itself:** play something on the PC and the AirPods come over; when the PC goes quiet, they're let go.
- **Battery** for each AirPod and the case.
- **Pauses** when you take an AirPod out.
- **With the optional proxy:** noise control, both devices on the card, and faster switching.

It has no accounts and no telemetry, and it doesn't go online.

## What has been tested

On one PC: Windows 11, a Realtek USB Bluetooth adapter and AirPods Pro 2 (USB-C).

| Part | State |
|---|---|
| Hear both | Works in a standalone test. It stuttered in some runs and was smooth in the last one; the cause isn't known |
| Hear both inside the app | Connects and disconnects; the sound still needs checking |
| Switching by itself | Passes the automatic tests; not yet checked by ear |
| The proxy and the installer | Not installed or tried on this PC yet |

## Build and run

No SDK is needed: it uses the C# compiler that comes with Windows.

```
build.cmd            Dualcast.exe and hfp.exe
build-hci.cmd        DualcastProxy.exe (optional)
build-setup.cmd      all of it, plus DualcastSetup.exe (a single-file download also needs Inno Setup 6)
```

Pair your AirPods with Windows, then start `Dualcast.exe`. It lives in the tray, by the clock.

## Hear both

1. Pair your iPhone with the PC as well: *Settings › Bluetooth & devices › Add device*.
2. Click the tray icon and switch on **Hear both**. The AirPods come to the PC, then the iPhone connects to it.
3. Play something on the iPhone. If it comes out of the phone, choose this PC in the iPhone's Control Centre.

**One AirPod each**, under *Settings › More options*, puts the iPhone on the left and the PC on the right.

Limits:
- The iPhone's sound arrives a little late.
- The AirPods' microphone doesn't work for iPhone calls while it's on.
- One Bluetooth adapter carries both sounds, so it can stutter. Disconnecting the AirPods in the iPhone's own Bluetooth
  settings may help.

## Shortcuts and command line

- **Ctrl+Alt+A:** bring the AirPods here, or send them back.
- **Ctrl+Alt+M:** Hear both. If another program has that shortcut, it's **Ctrl+Alt+B**.
- **Ctrl+Alt+N:** next noise control mode (with the proxy).

```
Dualcast connect | disconnect | toggle | hearboth | status
Dualcast anc | transparency | adaptive | off
```

## The proxy (optional)

Windows doesn't let apps use the Bluetooth channel that AirPods use for Apple's own protocol. The proxy gets around that by
running the PC's Bluetooth adapter through a local service. It uses Windows' own WinUSB driver and
[usbip-win2](https://github.com/vadimgrn/usbip-win2), whose drivers are signed by Microsoft, so Test Mode stays off and
Secure Boot stays on.

**It replaces your Bluetooth driver while it runs.** The original is backed up first and put back whenever the proxy stops.
Bluetooth keyboards, mice and controllers can lose their pairing. Read [hci/README.md](hci/README.md) before you install it.

```
DualcastProxy.exe --status               changes nothing
DualcastProxy.exe --install-service      as administrator
DualcastProxy.exe --uninstall-service    as administrator
DualcastProxy.exe --restore-bluetooth    as administrator, if Bluetooth stops working
```

## Files

Settings are in `settings.txt` and the log is `dualcast.log`, both next to the program. Quit Dualcast before you edit the
settings. *Settings › Report a problem* saves a zip to your Desktop with Bluetooth addresses and names hidden, and sends nothing.

| File | What's in it |
|---|---|
| `Dualcast.cs` | The app, battery broadcasts and switching |
| `Mix.cs` | Hear both |
| `Glass.cs`, `Links.cs`, `MorePage.cs`, `DevicesPage.cs`, `NewPage.cs` | The card and its pages |
| `Audio.cs`, `Comfort.cs`, `Hush.cs` | Windows sound, volume and the microphone |
| `Aap.cs`, `AppAap.cs` | Apple's AirPods protocol, through the proxy |
| `SelfTest.cs` | `Dualcast.exe --selftest selftest.txt` |
| `hci/` | The proxy |

## Credits

- [PodPC](https://github.com/jallkay/PodPC) by jallkay (MIT): the app this is based on.
- [Gumko/airpods-native-win](https://github.com/Gumko/airpods-native-win) (MIT): the proxy's design and safety model.
- [LibrePods](https://github.com/librepods-org/librepods) and others for documenting the protocol. None of their code is used.

See [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). AirPods, iPhone and Mac are trademarks of
Apple Inc. This project is not affiliated with Apple.
