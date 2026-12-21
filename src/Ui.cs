using System;
using System.Globalization;
using System.IO;
using System.Windows;

namespace AudioHub
{
    internal enum Language { Automatic, English, Portuguese }

    // A preference stores only the display mode. Windows device names are left as supplied.
    internal static partial class Ui
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioHub", "language.txt");
        public static Language Mode { get; private set; }
        public static bool Portuguese => IsPortuguese(Mode, CultureInfo.CurrentUICulture);
        internal static bool IsPortuguese(Language mode, CultureInfo culture) =>
            mode == Language.Portuguese || (mode == Language.Automatic && culture.TwoLetterISOLanguageName == "pt");

        public static void Load(string path = null)
        {
            Mode = Language.Automatic;
            try
            {
                var value = File.ReadAllText(path ?? FilePath).Trim();
                if (value == "pt") Mode = Language.Portuguese;
                else if (value == "en") Mode = Language.English;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static bool Select(Language mode, string path = null)
        {
            Mode = mode;
            var file = path ?? FilePath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, mode == Language.Portuguese ? "pt" : mode == Language.English ? "en" : "auto");
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public static void Apply(ResourceDictionary resources)
        {
            resources["Text.CallsTitle"] = CallsTitle;
            resources["Text.PhoneCalls"] = PhoneCalls;
            resources["Text.CallsHelp"] = CallsHelp;
            resources["Text.SelectedOutput"] = SelectedOutput;
            resources["Text.SelectedMic"] = SelectedMic;
            resources["Text.CallsWarning"] = CallsWarning;
            resources["Text.CallsApply"] = CallsApply;
            resources["Text.CallsKeep"] = CallsKeep;
            resources["Text.BluetoothAudio"] = BluetoothAudio;
            resources["Text.ChoosePhone"] = ChoosePhone;
            resources["Text.PhoneLabel"] = PhoneLabel;
            resources["Text.SearchingPhones"] = SearchingPhones;
            resources["Text.RefreshDevices"] = RefreshDevices;
            resources["Text.Connect"] = Connect;
            resources["Text.Devices"] = Devices;
            resources["Text.SoundSettings"] = SoundSettings;
            resources["Text.Defaults"] = Defaults;
            resources["Text.ChoosePlayback"] = ChoosePlayback;
            resources["Text.PlayThrough"] = PlayThrough;
            resources["Text.ChooseMicrophone"] = ChooseMicrophone;
            resources["Text.MicLabel"] = MicLabel;
            resources["Text.VolumeLabel"] = VolumeLabel;
            resources["Text.MeterHint"] = MeterHint;
            resources["Text.MuteHint"] = MuteHint;
            resources["Text.RecordHint"] = RecordHint;
            resources["Text.Record"] = Record;
            resources["Text.WhatsAppHint"] = WhatsAppHint;
            resources["Text.CallsHint"] = CallsHint;
            resources["Text.Calls"] = Calls;
            resources["Text.BluetoothSettings"] = BluetoothSettings;
            resources["Text.MixerHint"] = MixerHint;
            resources["Text.Power"] = Power;
            resources["Text.PowerTitle"] = PowerTitle;
            resources["Text.PowerHelp"] = PowerHelp;
            resources["Text.PowerNote"] = PowerNote;
            resources["Text.RadioLabel"] = RadioLabel;
            resources["Text.DisablePower"] = DisablePower;
            resources["Text.EnablePower"] = EnablePower;
            ExtraResources(resources);
            resources["Text.PowerRefresh"] = PowerRefresh;
            resources["Text.PowerClose"] = PowerClose;
            resources["Text.HideHint"] = HideHint;
            resources["Text.Hide"] = Hide;
            resources["Text.RecordTitle"] = RecordTitle;
            resources["Text.VoiceRecording"] = VoiceRecording;
            resources["Text.ReadyToRecord"] = ReadyToRecord;
            resources["Text.StartRecording"] = StartRecording;
            resources["Text.SaveAs"] = SaveAs;
            resources["Text.Discard"] = Discard;
            resources["Text.Destination"] = Destination;
            resources["Text.SendToPhone"] = SendToPhone;
            resources["Text.AutoRetry"] = AutoRetry;
            resources["Text.AutoRetryHint"] = AutoRetryHint;
            resources["Text.Repair"] = Repair;
            resources["Text.RepairHint"] = RepairHint;
            resources["Text.LanguageTitle"] = LanguageTitle;
        }

        private static string Pick(string en, string pt) => Portuguese ? pt : en;

        public static string ChooseMicBeforeRecord => Pick("Select a microphone before recording.", "Selecione um microfone antes de gravar.");
        public static string MicUnavailable => Pick("The selected microphone is no longer available.", "O microfone escolhido não está mais disponível.");
        public static string RecordingFailed => Pick("Could not finish recording. Check the microphone and try again.", "Não foi possível finalizar o áudio.");
        public static string RetryDevice => Pick("Reconnect the device and try again.", "Reconecte o dispositivo e tente novamente.");
        public static string WindowsSoundDevice => Pick("Choose a device in Windows Sound settings.", "Escolha o dispositivo em Som do Windows.");
        public static string NoOutput => Pick("No playback devices available", "Sem saída disponível");
        public static string NoMic => Pick("No microphone available", "Nenhum microfone disponível");
        public static string ChooseDevice => Pick("Choose a device", "Escolher dispositivo");
        public static string CommunicationsDevice => Pick("Default device for calls", "Dispositivo de chamadas");
        public static string SetBoth => Pick("Use for media and calls", "Usar para mídia e chamadas");
        public static string SwitchFailed => Pick("Could not switch devices. Check Windows Sound settings.", "Não foi possível mudar o dispositivo. Confira as opções em Som do Windows.");
        public static string Unmute => Pick("Unmute Windows audio", "Ativar som do Windows");
        public static string Mute => Pick("Mute Windows audio", "Silenciar som do Windows");
        public static string CheckPairing => Pick("Check that Bluetooth is on and the phone is paired.", "Confira o Bluetooth e o pareamento do celular.");
        public static string PhoneClosed => Pick("The phone ended the connection. Try again.", "O celular encerrou a conexão. Tente novamente.");
        public static string Denied => Pick("Windows declined the connection. Check Bluetooth settings.", "O Windows recusou a conexão. Confira o Bluetooth.");
        public static string ChoosePhoneBeforeRecord => Pick("Select a phone in the main window.", "Selecione um celular na janela principal.");
        public static string DiscardQuestion => Pick("Close and discard this recording?", "Fechar e descartar a gravação?");
        public static string CancelTransfer => Pick("Cancel transfer", "Cancelar transferência");
        public static string SendToPhone => Pick("Send to phone", "Transferir para o celular");
        public static string ReadyToRecord => Pick("Ready to record", "Pronto para gravar");
        public static string StartRecording => Pick("Start recording", "Iniciar gravação");
        public static string OpeningMic => Pick("Opening microphone…", "Abrindo microfone…");
        public static string Wait => Pick("Please wait…", "Aguarde…");
        public static string Recording => Pick("●  Recording", "●  Gravando");
        public static string StopRecording => Pick("Stop recording", "Finalizar gravação");
        public static string Preparing => Pick("Preparing audio…", "Preparando áudio…");
        public static string Playing => Pick("Playing", "Reproduzindo");
        public static string StopPlayback => Pick("Stop playback", "Parar de ouvir");
        public static string Transferring => Pick("Sending over Bluetooth", "Transferindo por Bluetooth");
        public static string RecordingReady => Pick("Recording ready", "Áudio pronto");
        public static string PlayRecording => Pick("Play recording", "Ouvir gravação");
        public static string RecordingHint => Pick("Record up to 10 minutes. Save the clip on this PC or send it to your phone over Bluetooth.", "Até 10 minutos por gravação. Você decide se quer salvar no PC ou enviar para o celular.");
        public static string LocalSaveHint => Pick("You can save this clip on your PC. To transfer a clip, select a compatible phone before recording.", "Salve o áudio no PC. Para transferir, selecione um celular compatível antes de gravar.");
        public static string ShareHint => Pick("Accept the M4A file on Android, then choose Share → WhatsApp to send it to a chat.", "Para compartilhar, aceite o arquivo M4A no Android e escolha Compartilhar → WhatsApp.");
        public static string MicInterrupted => Pick("Recording stopped unexpectedly. Check your microphone and try again.", "O microfone foi interrompido. Confira o dispositivo e tente novamente.");
        public static string MicMuted => Pick("Your microphone is muted or set to zero. Check Windows Sound settings.", "O microfone está sem volume ou silenciado. Confira Som do Windows.");
        public static string MicPermission => Pick("Allow desktop apps to access the microphone in Windows privacy settings.", "Permita o uso do microfone por aplicativos da área de trabalho nas configurações de privacidade do Windows.");
        public static string MicFailure => Pick("Could not open the microphone ({0:X8}).", "Não foi possível abrir o microfone ({0:X8}).");
        public static string AudioFailure => Pick("Could not finish recording. Check your microphone.", "Não foi possível finalizar o áudio. Confira o microfone.");
        public static string PlaybackFailed => Pick("Playback failed. Check the output device.", "Falha ao reproduzir. Confira a saída de som.");
        public static string CanSave => Pick("Could not play this recording. You can still save it.", "Não foi possível ouvir o áudio. Você ainda pode salvá-lo.");
        public static string Saved => Pick("Recording saved on this PC.", "Áudio salvo no computador.");
        public static string SaveFailed => Pick("Could not save the file. Choose another location.", "Não foi possível salvar. Escolha outro local.");
        public static string SendQuestion => Pick("Send this recording over Bluetooth to ", "Enviar esta gravação por Bluetooth para ");
        public static string ConfirmTransfer => Pick("Confirm transfer", "Confirmar transferência");
        public static string AcceptTransfer => Pick("Accept the Bluetooth transfer on your phone.", "Aceite o arquivo na notificação de Bluetooth do celular.");
        public static string Sending => Pick("Sending • ", "Transferindo • ");
        public static string TransferAccepted => Pick("Your phone accepted the file. Open it on Android and choose Share → WhatsApp.", "Transferência confirmada. No Android, abra o arquivo recebido e escolha Compartilhar → WhatsApp.");
        public static string TransferCanceled => Pick("Transfer canceled or timed out.", "Transferência cancelada ou tempo esgotado.");
        public static string TransferFailed => Pick("Transfer unconfirmed ({0:X8}). Try again or save the file.", "Transferência não confirmada ({0:X8}). Tente novamente ou salve o arquivo.");
        public static string ChooseWindowsMic => Pick("Choose a microphone in Windows Sound settings.", "Escolha um microfone em Som do Windows.");
        public static string CheckOutput => Pick("Check your output and select Connect phone.", "Confira a saída de mídia e clique em Conectar celular.");
        public static string RefreshFailed => Pick("Check Bluetooth on this PC and refresh the list.", "Confira o Bluetooth do PC e atualize a lista.");
        public static string PairAnother => Pick("Pair another phone…", "Parear outro celular…");
        public static string Connected => Pick("Connected", "Conectado");
        public static string Connecting => Pick("Connecting", "Conectando");
        public static string Searching => Pick("Searching", "Buscando");
        public static string Disconnected => Pick("Disconnected", "Desconectado");
        public static string Disconnect => Pick("Disconnect phone", "Desconectar celular");
        public static string Cancel => Pick("Cancel", "Cancelar");
        public static string PairPhone => Pick("Pair phone", "Parear celular");
        public static string Connect => Pick("Connect phone", "Conectar celular");
        public static string SearchingPhones => Pick("Searching…", "Buscando…");
        public static string NoPhones => Pick("No phones found", "Nenhum celular encontrado");
        public static string ChoosePhone => Pick("Choose a paired phone", "Escolher um celular pareado");
        public static string WaitingForPhone => Pick("Waiting for your phone. Keep Bluetooth on.", "Aguardando o celular. Mantenha o Bluetooth ativado.");
        public static string FindingPhones => Pick("Looking for paired phones…", "Procurando aparelhos pareados com este PC…");
        public static string PairHelp => Pick("Pair your phone with this PC, then refresh the list.", "Pareie o celular com o PC e atualize a lista.");
        public static string ListenTogether => Pick("Hear your phone and PC through the same headphones.", "Ouça o celular e o PC juntos no mesmo fone.");
        public static string SettingsHelp => Pick("Press Win + I to open Windows Settings.", "Abra Configurações do Windows com Win + I.");
        public static string OpenApp => Pick("Open AudioHub", "Abrir AudioHub");
        public static string Exit => Pick("Exit", "Sair");
        public static string Rejected => Pick("The phone did not confirm the transfer (0x{0:X2}).", "O celular não confirmou a transferência (0x{0:X2}).");
        public static string StartupError => Pick("Could not start AudioHub.\n", "Não foi possível abrir o receptor.\n");
        public static string NoContainer => Pick("Windows could not identify the phone. Save the clip on this PC.", "O Windows não identificou o celular. Salve o áudio no PC.");
        public static string DestinationError => Pick("Could not verify the Bluetooth destination. Refresh the list of phones.", "Não foi possível confirmar o destino Bluetooth. Atualize a lista de celulares.");
        public static string PhoneUnavailable => Pick("Could not access the paired phone.", "Não foi possível acessar o celular pareado.");
        public static string TransferUnavailable => Pick("Bluetooth file transfer is unavailable. Save the clip on this PC.", "Transferência Bluetooth indisponível. Salve o áudio no PC.");
        public static string TransferInterrupted => Pick("The Bluetooth transfer was interrupted.", "O Bluetooth interrompeu o envio.");
        public static string OpenAddress => Pick("Open this address in your browser — ", "Abra no navegador o endereço ");
        public static string NoOutputSelected => Pick("No output selected", "Sem saída");
        public static string NoMicSelected => Pick("No microphone selected", "Sem microfone");
        public static string CallsNeedPair => Pick("Connect an output device and a microphone to use them for calls.", "Conecte uma saída e um microfone para usar o par.");
        public static string CallsMatch => Pick("Windows already uses these devices for calls.", "Este par já é o padrão de comunicação do Windows.");
        public static string CallsDiffer => Pick("Windows uses different devices for calls. You can switch to the devices shown above.", "O Windows usa outros padrões de comunicação. Você pode aplicar o par acima para chamadas.");
        public static string OpenPhoneLink => Pick("Open Phone Link", "Abrir Vincular ao Celular");
        public static string CallsApplyFailed => Pick("Could not apply these devices. Check Windows Sound settings.", "Falha ao aplicar o par. Confira os dispositivos em Som do Windows.");
        public static string RecordTitle => Pick("AudioHub — Record audio", "AudioHub — Gravar áudio");
        public static string VoiceRecording => Pick("Voice recording", "Mensagem de voz");
        public static string SaveAs => Pick("Save as…", "Salvar como…");
        public static string Discard => Pick("Discard", "Descartar");
        public static string Destination => Pick("Bluetooth destination", "Destino Bluetooth");
        public static string BluetoothAudio => Pick("Bluetooth audio", "Áudio Bluetooth");
        public static string PhoneLabel => Pick("Phone", "Celular");
        public static string RefreshDevices => Pick("Refresh phones and audio devices", "Atualizar celulares e saídas");
        public static string Devices => Pick("Audio devices", "Dispositivos de áudio");
        public static string SoundSettings => Pick("Sound settings", "Som do Windows");
        public static string Defaults => Pick("Your choices set the Windows defaults for media and calls.", "A seleção altera os padrões de mídia e chamadas do Windows.");
        public static string ChoosePlayback => Pick("Choose an output device", "Escolher ouvir em");
        public static string PlayThrough => Pick("Play through", "Ouvir em");
        public static string ChooseMicrophone => Pick("Choose a microphone", "Escolher microfone");
        public static string MicLabel => Pick("Microphone", "Microfone");
        public static string VolumeLabel => Pick("Windows volume", "Volume do Windows");
        public static string MeterHint => Pick("Combined output level for phone and PC audio", "Nível de áudio da saída inteira, incluindo o PC");
        public static string MuteHint => Pick("Mute or unmute playback", "Ativar ou silenciar a saída");
        public static string RecordHint => Pick("Record, preview, save or send a voice clip to your phone", "Gravar, ouvir, salvar e transferir uma mensagem para o celular");
        public static string Record => Pick("Record audio", "Gravar áudio");
        public static string WhatsAppHint => Pick("Open WhatsApp Web to record with your PC microphone", "Abrir WhatsApp Web para gravar pelo microfone do computador");
        public static string CallsHint => Pick("Manage calls with Phone Link", "Chamadas pelo Vincular ao Celular");
        public static string Calls => Pick("Calls", "Ligações");
        public static string BluetoothSettings => Pick("Bluetooth settings", "Configurações de Bluetooth");
        public static string MixerHint => Pick("Windows volume mixer", "Mixer de volume do Windows");
        public static string HideHint => Pick("Keep receiving audio in the system tray", "Manter o receptor ativo junto ao relógio");
        public static string Hide => Pick("Minimize to tray", "Minimizar na bandeja");
        public static string CallsTitle => Pick("AudioHub — Calls", "AudioHub — Ligações");
        public static string PhoneCalls => Pick("Phone calls", "Ligações do celular");
        public static string CallsHelp => Pick("Open Calls in Phone Link and grant access on Android. Answer incoming calls from the Windows notification.", "No Vincular ao Celular, selecione Chamadas e permita o acesso no Android. Atenda no aviso do Windows.");
        public static string SelectedOutput => Pick("Selected output", "Saída selecionada");
        public static string SelectedMic => Pick("Selected microphone", "Microfone selecionado");
        public static string CallsWarning => Pick("Use a USB or wired headset. Phone Link does not support relaying Android phone calls to a Bluetooth headset.", "Prefira um fone USB ou com fio. O Vincular ao Celular não oferece suporte ao repasse de ligações do Android para outro fone Bluetooth.");
        public static string CallsApply => Pick("Use for calls and open Phone Link", "Usar para chamadas e abrir");
        public static string CallsKeep => Pick("Open without changing defaults", "Abrir sem alterar os padrões");
        public static string LanguageTitle => Pick("Language", "Idioma");
        public static string Power => Pick("Power", "Energia");
        public static string PowerTitle => Pick("Bluetooth power saving", "Energia do Bluetooth");
        public static string PowerHelp => Pick(
            "Choose whether Windows can turn off an idle Bluetooth adapter while the computer is awake.",
            "Escolha se o Windows pode desligar o adaptador Bluetooth por inatividade enquanto o PC estiver ligado.");
        public static string PowerNote => Pick(
            "This setting persists after AudioHub closes. Turning power saving off may reduce battery life. Transmit power is unchanged.",
            "O ajuste permanece após fechar o AudioHub. Desativar a economia pode gastar mais bateria. A potência de transmissão continua a mesma.");
        public static string RadioLabel => Pick("Bluetooth adapter on this PC", "Adaptador Bluetooth deste PC");
        public static string DisablePower => Pick("Disable power saving…", "Desativar economia de energia…");
        public static string PowerRefresh => Pick("Refresh", "Atualizar");
        public static string PowerClose => Pick("Close", "Fechar");
        public static string PowerReading => Pick("Checking adapters…", "Verificando adaptadores…");
        public static string ChooseRadio => Pick("Choose an adapter to continue.", "Escolha um adaptador para continuar.");
        public static string NoRadio => Pick("No local Bluetooth adapter found.", "Nenhum adaptador Bluetooth local encontrado.");
        public static string PowerOn => Pick("Power saving is on.", "Economia de energia ativada.");
        public static string PowerOff => Pick("Power saving is off.", "Economia de energia desativada.");
        public static string PowerUnsupported => Pick("This driver does not expose a power saving switch.", "Este driver não oferece o controle de economia de energia.");
        public static string PowerUnknown => Pick("Could not read this setting. Refresh to try again.", "Não foi possível consultar o ajuste. Clique em Atualizar.");
        public static string PowerAdmin => Pick("Windows requires administrator permission to check this setting.", "O Windows exige permissão de administrador para verificar este ajuste.");
        public static string PowerQuestion => Pick(
            "Disable power saving for this Bluetooth adapter?\n\n{0}\n\nThis change persists and may reduce battery life. Windows may ask for administrator permission.",
            "Desativar a economia de energia deste adaptador Bluetooth?\n\n{0}\n\nA mudança é permanente até ser desfeita e pode reduzir a duração da bateria. O Windows pode pedir permissão de administrador.");
        public static string PowerApplying => Pick("Applying and checking the setting…", "Aplicando e verificando o ajuste…");
        public static string PowerCanceled => Pick("Canceled. No settings changed.", "Cancelado. Nenhuma alteração foi feita.");
        public static string PowerFailed => Pick("Could not confirm the change. Refresh to check the setting.", "Não foi possível confirmar a alteração. Clique em Atualizar para conferir.");
        public static string PowerMissing => Pick("Adapter or setting unavailable. Refresh the list.", "Adaptador ou ajuste indisponível. Atualize a lista.");
        public static string Automatic => Pick("Automatic (Windows)", "Automático (Windows)");
        public static string LanguageSaveFailed => Pick("Language changed for this session. The preference could not be saved.", "O idioma mudou nesta sessão. Não foi possível salvar a preferência.");
        public static string MediaHint => Pick("On your phone, choose this PC as the media output.", "No celular, selecione este PC como saída de mídia.");
        public static string ReceiverUnavailable => Pick("Windows rejected the Bluetooth audio request (0x80070016). Check Bluetooth on the PC.", "O Windows recusou o áudio Bluetooth (0x80070016). Confira o Bluetooth do PC.");
        public static string PhonePlaying => Pick("Receiving audio from your phone.", "Recebendo áudio do celular.");
        public static string PhoneQuiet => Pick("No phone audio detected. Press play or select Reconnect.", "Sem sinal de áudio do celular. Dê play ou clique em Reconectar.");
        public static string PhoneMuted => Pick("Phone audio is muted in the Windows mixer.", "O som do celular está silenciado no mixer do Windows.");
        public static string Repair => Pick("Restart Bluetooth audio…", "Reiniciar áudio Bluetooth…");
        public static string RepairHint => Pick("Use this if the connection fails or you hear no phone audio. Requires confirmation.", "Use se a conexão falhar ou ficar sem som. Requer confirmação.");
        public static string RepairQuestion => Pick(
            "Restart the Windows Bluetooth audio service and reconnect this phone?\n\nBluetooth audio and playback controls on other devices may stop briefly. Pairings will be kept. Windows may ask for administrator permission.",
            "Reiniciar o serviço de áudio Bluetooth do Windows e reconectar este celular?\n\nO áudio e os controles de outros dispositivos Bluetooth podem parar por alguns segundos. Os pareamentos serão mantidos. O Windows pode pedir permissão de administrador.");
        public static string Repairing => Pick("Restarting audio", "Reiniciando");
        public static string RepairProgress => Pick("Waiting for the Bluetooth audio service…", "Aguardando o serviço de áudio Bluetooth…");
        public static string RepairFailed => Pick("Could not restart Bluetooth audio. Check the AVCTP service (BthAvctpSvc) and administrator permissions.", "Falha ao reiniciar o áudio Bluetooth. Confira o serviço AVCTP (BthAvctpSvc) e as permissões de administrador.");
        public static string RepairCanceled => Pick("Bluetooth audio restart canceled.", "Reinício do áudio Bluetooth cancelado.");
        public static string Retrying => Pick("Reconnecting", "Reconectando");
        public static string RetryNow => Pick("Retry now", "Tentar agora");
        public static string Reopen => Pick("Reconnect", "Reconectar");
        public static string ReopenHint => Pick("Reopen the audio connection without pairing again", "Reabrir o áudio sem refazer o pareamento");
        public static string RetryIn => Pick("Retrying in {0}s.", "Nova tentativa em {0}s.");
        public static string StopRetry => Pick("Stop reconnecting", "Parar de reconectar");
        public static string AutoRetry => Pick("Reconnect after signal loss", "Reconectar após queda");
        public static string AutoRetryHint => Pick("Retry this phone while AudioHub is running. Disconnect stops retries.", "Tentar este celular enquanto o AudioHub estiver aberto. Desconectar interrompe as tentativas.");
        public static string ConnectionDropped => Pick("The phone disconnected.", "O celular desconectou.");
        public static string MissingSource => Pick("The paired phone is unavailable. Bring it closer and check Bluetooth.", "Celular indisponível. Aproxime o aparelho e confira o Bluetooth.");
        public static string ConnectionTimeout => Pick("The phone did not respond in time. Check Bluetooth on both devices.", "O celular não respondeu a tempo. Confira o Bluetooth nos dois dispositivos.");
        public static string RetryHint => Pick("Try again or restart Bluetooth audio.", "Tente novamente ou reinicie o áudio Bluetooth.");
        public static string UnknownConnection => Pick("Could not connect ({0}). Check Bluetooth on your phone.", "Falha ao conectar ({0}). Confira o Bluetooth do celular.");
        public static string M4aFilter => Pick("M4A audio", "Áudio M4A");
        public static string Restarting => Pick("Looking for the same phone again…", "Buscando o mesmo celular novamente…");
    }
}
