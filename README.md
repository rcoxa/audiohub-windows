# AudioHub for Windows

Listen to your phone and PC through the same headphones. AudioHub turns a Windows PC into a Bluetooth audio receiver, so you can watch a video on your phone and still hear your desktop apps.

<p align="center">
  <img src="docs/preview.png" width="390" alt="AudioHub with a paired Android phone, USB headphones and a headset microphone. The device names are examples.">
</p>

## Quick start

1. Open **Releases** on this repository and download **AudioHub.zip** from the latest release. Extract it and run **AudioHub.exe**. No installer is required.
2. Connect your headphones to the PC. Pair your phone with the PC in Windows Bluetooth settings.
3. Select your phone in AudioHub. Under **Play through**, choose your headphones or speakers.
4. Click **Connect phone** and start playback on your phone. If sound stays on the phone, select the PC as its media output.
5. Choose **Minimize to tray** to keep listening. Click the tray icon to return. Closing the window releases the Bluetooth connection.

**Requirements**

Windows 10 version 2004 or later, or Windows 11, on x64 hardware with .NET Framework 4.8 or later. Bluetooth playback requires a compatible adapter and a paired phone that supports [Bluetooth audio streaming to Windows](https://learn.microsoft.com/en-us/windows/apps/develop/media-playback/enable-remote-audio-playback).

## Language

The same executable supports English and Portuguese. On first launch, AudioHub uses Portuguese if the Windows display language is Portuguese and English otherwise. Open the **EN / PT** globe menu to switch immediately or choose **Automatic (Windows)** to follow Windows again. Changing languages keeps your audio connection open. Device names come directly from Windows.

## Optional Windows service

AudioHub asks once per Windows account on the first visible launch. Choose **No** to stay portable. The **Windows service** button lets you install or remove the service later. Neither option is applied without confirmation. Administrator permission is required.

- **Yes** installs `AudioHubSession` under Local Service, copies the executable to Program Files and registers the tray client at sign-in for the account that chose it. The service starts at boot and signals the client on sign-in, unlock and resume.
- The tray client handles Bluetooth and playback in your signed-in Windows session. It tries to connect when exactly one compatible audio source is paired. If there are several, choose a phone yourself. Manually disconnecting stops automatic attempts in that session.
- Closing AudioHub ends playback until you reopen it or sign in again. To stop automatic startup, open **Windows service** and confirm removal. Keep the portable copy for future use. Remove a previously installed service before installing a newer portable release.

## If you walk out of Bluetooth range

Leave **Reconnect after signal loss** checked to retry the last connected phone, even while AudioHub is in the system tray. AudioHub looks up the device again before each attempt. It checks the Windows device identity, so a different phone with the same name cannot take its place.

- The first retry starts after two seconds. Later attempts wait up to one minute each. **Retry now** skips the countdown.
- **Stop reconnecting** or **Disconnect phone** stops automatic retries. Closing AudioHub also stops them.
- If Windows shows a connection but audio has stopped, check the phone's media output and volume. Select **Reconnect** to reopen the stream. You usually do not need to pair again.
- If you intentionally removed the pairing, pair the phone in Windows, refresh the device list and select it again.

### If the phone still fails to connect or stays silent

1. After a connection error, select **Restart Bluetooth audio…** under the retry controls. This option is also available while connected, in case the phone is playing but you hear nothing.
2. Read the warning and select **Yes** to continue. The default is **No**. Windows may ask for administrator permission.
3. AudioHub restarts the Windows AVCTP service (`BthAvctpSvc`) and tries the same phone again. Resume playback on the phone if it paused.

This action can briefly interrupt Bluetooth audio or playback controls on other devices. It keeps pairings, the Bluetooth adapter and the main Windows Audio service intact. Automatic retries never restart services or ask for administrator access. If you decline the confirmation, AudioHub leaves the current connection alone.

## Bluetooth power saving

If Bluetooth drops after a period of inactivity, open **Power** at the bottom of the main window. You can check this setting even when no phone is connected.

1. If Windows detects more than one local Bluetooth adapter, select the one you want to configure.
2. Choose **Disable power saving…** to keep the adapter awake or **Enable power saving…** to let Windows suspend it while idle. Check the adapter name and confirm. Both prompts default to **No**.
3. If Windows asks for administrator permission, approve it to continue. AudioHub verifies the new setting on that same adapter. **Refresh** reads the setting again. Some drivers do not expose this switch.

The preference persists after AudioHub closes. Disabling power saving can increase battery use. It does not increase transmit power or change Wi-Fi, USB hubs, the Windows power plan or pairings. See [Microsoft's Bluetooth troubleshooting guide](https://support.microsoft.com/en-us/windows/hardware/bluetooth/bluetooth-keeps-disconnecting-in-windows).

## Phone files over Bluetooth

For individual transfers, choose **Phone files → Send / receive in Windows**. The Windows Bluetooth File Transfer wizard lets you send a local file or wait for a file shared from Android. No companion app is required for this option.

### Browse a shared Android folder

The file browser is built into AudioHub. It uses a separate, authenticated Bluetooth connection to **AudioHub Files** for Android 8 or later. Many phones support basic file transfers without providing access to their folders.

1. Download **AudioHub-Files.apk** from the same release as the Windows ZIP. Install it on Android and open **AudioHub Files**. For updates, keep using APKs signed with the same certificate.
2. Pair the PC and phone in Bluetooth settings. On Android, allow Nearby devices if prompted, choose the paired PC and select **Choose folder**. Grant access to a subfolder containing the files you want to share. Android may restrict access to storage roots and protected folders.
3. Select **Start sharing** and leave the app in the foreground. On Windows, select the phone in AudioHub and open **Phone files → Browse**.
4. Double-click folders to navigate, or choose a file and **Save to PC**. Use **Upload file** or enter a folder name and select **Create folder**. Confirm the destination before writing. Pick a new name if a file already exists.
5. Tap **Stop sharing** on Android or leave the sharing screen to end the session. The screen stays awake during sharing. Keep both devices nearby until a transfer completes.

Only the selected paired computer can access the chosen folder and its subfolders during the session. The app supports listing, downloading, uploading new files and creating folders. It provides no remote delete or overwrite command. A folder can contain up to 20,000 listed items and a path can have up to 128 components. The browser runs inside AudioHub and does not mount a Windows drive.

## Audio devices

AudioHub lists active Windows playback and recording devices. Pick them independently, for example Bluetooth headphones and a USB microphone. The list updates when devices connect or disconnect.

**Selecting a device changes the Windows defaults for media and calls.** The selection remains in effect after you close AudioHub. Apps with their own device preferences may need a separate adjustment.

- **Windows volume** controls the entire playback device. The meter shows the combined audio level. Use your phone's media volume to adjust the phone separately.
- **Connected** means Windows opened the link. When Windows exposes a matching A2DP session on the current output, the line below the connection button shows whether it has recently carried audio, gone quiet or been muted in the mixer. A paused video will also show as quiet. If the session cannot be identified, AudioHub shows a general media output hint.
- **Mixer** opens the Windows volume mixer. **Sound settings** lets you check the selected devices or switch them manually.
- If a video sounds out of sync, try wired or USB headphones. Sending audio over Bluetooth twice can add delay.

## Voice recordings and calls

| Goal | How to do it |
| --- | --- |
| Record a clip | Choose a microphone, then select **Record audio** and **Start recording**. Stop to preview, save or discard the M4A clip. The limit is 10 minutes. |
| Send a clip to Android | Select a paired phone before recording. Choose **Send to phone**, confirm the destination and accept the Bluetooth transfer on the phone. The phone must support OBEX Object Push. |
| Share a clip in a chat | Open the received file on Android and choose **Share**. Pick the app and conversation yourself. |
| Send a WhatsApp voice message | Choose **WhatsApp Web**, open a chat and record using the browser's microphone control. Check its microphone permission and selected input. |
| Answer cellular calls | Select **Calls** to open Microsoft Phone Link. Set up calls and grant the required permissions on Android. Answer from the Windows notification. |

AudioHub receives media over Bluetooth. Its recorder creates audio files. It cannot supply a live microphone to arbitrary Android apps. Phone Link handles cellular calls separately. For those calls, use a wired or USB headset because [Phone Link does not support forwarding Android calls to a Bluetooth headset](https://support.microsoft.com/en-us/windows/apps/phonelink/troubleshooting-calls-in-the-phone-link).

## Privacy

- A local marker in `%LOCALAPPDATA%\\AudioHub` records that the service prompt was shown. Installing the service also registers a Windows sign-in entry for the tray app.
- The Android companion uses Bluetooth and the system folder picker. It has no Internet permission. Bluetooth transfers do not require a cloud account.

- The device list comes from Windows at runtime. AudioHub keeps no device history or analytics logs.
- The signal indicator reads numeric levels from Windows. It does not capture or store the audio.
- Your language choice is saved as `auto`, `en` or `pt` in `%LOCALAPPDATA%\AudioHub\language.txt`. The last phone and retry state stay in memory only.
- The recorder starts only when you select **Start recording**. Clips stay in memory until discarded or closed. Files you save or transfer remain at their destinations.
- AudioHub asks for confirmation before uploading files. AudioHub never chooses a chat or sends a message to a contact.
- Phone Link and WhatsApp Web are optional external services. Bluetooth playback and local recording work independently of them.
- When sharing screenshots or bug reports, remove personal information and device names first.

## Build from source

Use Windows x64, PowerShell, the C# compiler from Visual Studio 2022 or Build Tools, and Windows SDK 10.0.19041 or later. The build uses Windows and .NET Framework assemblies. No NuGet restore or API credentials are required.

```powershell
.\build.ps1 -Test -Package
```

The build creates `build\AudioHub.exe` and checks that `build\AudioHub.zip` contains one identical executable. Offline tests cover both languages, connection recovery, restart confirmation and cancellation, adapter selection, power saving consent and verification, signal detection, device menus, dialog states and Bluetooth file transfer framing. They use simulated devices and do not change power settings, restart services, access a microphone or send a file.

Use `-Preview` to regenerate the README image with sample device names. Run the app with `--connect` to connect when exactly one compatible source and an active output are available. Add `--tray` to minimize after connecting.

The app uses WPF, Windows Runtime and Core Audio. Device switching relies on the internal Windows `IPolicyConfig` interface. If switching fails on a particular build of Windows, use **Sound settings**.

### Android companion

Use JDK 17 or 21 with Android SDK Platform 35 and Build Tools 35.0.0. Set `ANDROID_HOME` and `JAVA_HOME` if needed. Build the Windows tests first, then run the Android build from the repository root.

```powershell
.\build.ps1 -Test -Package
.\android\build.ps1 -Test
```

The second command runs the C# and Java protocol implementations against each other using synthetic files and produces an unsigned APK. To sign your own build, supply `-Keystore` and `-KeyAlias` and set the `AUDIOHUB_STORE_PASSWORD` environment variable for the process. Keep your signing material outside the repository. An independently signed build cannot update an APK signed by a different publisher.
