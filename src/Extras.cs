using System.Windows;

namespace AudioHub
{
    internal static partial class Ui
    {
        private static void ExtraResources(ResourceDictionary resources)
        {
            resources["Text.Service"] = Service;
            resources["Text.Files"] = Files;
            resources["Text.FilesTitle"] = FilesTitle;
        }

        public static string EnablePower => Pick("Enable power saving…", "Reativar economia de energia…");
        public static string EnableQuestion => Pick(
            "Allow Windows to turn off this idle Bluetooth adapter to save power?\n\n{0}\n\nThis can interrupt idle connections. Windows may ask for administrator permission.",
            "Permitir que o Windows desligue este adaptador Bluetooth por inatividade para economizar energia?\n\n{0}\n\nIsso pode interromper conexões ociosas. O Windows pode pedir permissão de administrador.");
        public static string Service => Pick("Windows service", "Serviço do Windows");
        public static string InstallService => Pick(
            "Install AudioHub as a Windows service?\n\nWindows will start the service at boot. At sign-in, AudioHub will open in your system tray and try to connect if there is just one paired audio source. After sleep or unlock the service can request a retry.\n\nRequires administrator permission and copies AudioHub to Program Files.",
            "Instalar o AudioHub como serviço do Windows?\n\nO serviço inicia com o Windows. Ao entrar na sua conta, o AudioHub abre na bandeja e tenta conectar se houver apenas uma fonte de áudio pareada. Após suspensão ou desbloqueio, o serviço pode solicitar uma nova tentativa.\n\nExige permissão de administrador e copia o AudioHub para Arquivos de Programas.");
        public static string Once => Pick("Choose No to keep using the portable app. This question appears once. You can change your choice under Windows service.",
            "Escolha Não para manter o uso portátil. Esta pergunta aparece uma vez. Você pode mudar de ideia em Serviço do Windows.");
        public static string RemoveService => Pick(
            "AudioHub is installed as a Windows service. Remove the service and stop automatic startup?\n\nThe portable copy remains available. Removing the service affects the whole PC.",
            "O AudioHub está instalado como serviço. Remover o serviço e parar a inicialização automática?\n\nA cópia portátil continuará disponível. A remoção afeta todo o PC.");
        public static string ServiceOn => Pick("Service installed. The tray app will start at your next sign-in.", "Serviço instalado. O AudioHub abrirá na bandeja no próximo login.");
        public static string ServiceOff => Pick("Service removed. The current window will stay open.", "Serviço removido. A janela atual continuará aberta.");
        public static string ServiceFailed => Pick("Could not complete the change. Check administrator permissions and the AudioHub service in Windows.",
            "Não foi possível concluir a alteração. Confira as permissões de administrador e o serviço AudioHub no Windows.");
        public static string Files => Pick("Phone files", "Arquivos do celular");
        public static string FilesTitle => Pick("Bluetooth files", "Arquivos por Bluetooth");
        public static string FilesScope => Pick("Only the folder shared from Android will appear here.", "Só a pasta autorizada no Android ficará disponível aqui.");

        public static string FilesHelp => Pick("Use the Windows wizard for ordinary Bluetooth transfers. To browse folders, open AudioHub Files on Android and share a folder with this computer.",
            "Para enviar e receber arquivos avulsos, use o assistente do Windows. Para navegar, abra o AudioHub Files no Android e compartilhe uma pasta com este computador.");
        public static string EnableFiles => Pick("Start sharing in AudioHub Files on Android, then select Browse.", "Inicie o compartilhamento no AudioHub Files do Android e clique em Explorar.");
        public static string FilesFailed => Pick("Transfer failed. Check Bluetooth and sharing on Android, then try again.", "Falha na transferência. Confira o Bluetooth e o compartilhamento no Android e tente novamente.");
        public static string EntryName => Pick("Name", "Nome");
        public static string EntryType => Pick("Type", "Tipo");
        public static string EntrySize => Pick("Size", "Tamanho");
        public static string FileLabel => Pick("File", "Arquivo");
        public static string Folder => Pick("Folder", "Pasta");
        public static string Shared => Pick("Shared folder", "Pasta compartilhada");
        public static string Up => Pick("Parent folder", "Pasta anterior");
        public static string Browse => Pick("Browse", "Explorar");
        public static string FolderName => Pick("New folder name", "Nome da nova pasta");
        public static string NewFolder => Pick("Create folder", "Criar pasta");
        public static string OpenFolder => Pick("Open folder", "Abrir pasta");
        public static string Download => Pick("Save to PC", "Salvar no PC");
        public static string Upload => Pick("Upload file", "Enviar arquivo");
        public static string Wizard => Pick("Send / receive in Windows", "Enviar / receber no Windows");
        public static string WizardHint => Pick("Open Bluetooth File Transfer in Windows.", "Abrir Transferência de Arquivos Bluetooth do Windows.");
        public static string EmptyFolder => Pick("This folder is empty.", "Pasta vazia.");
        public static string Working => Pick("Waiting for the phone…", "Aguardando o celular…");
        public static string FolderReady => Pick("Double-click a folder to open it or a file to save it.", "Dê dois cliques em uma pasta para abrir ou em um arquivo para salvar.");
        public static string BytesTransferred => Pick("{0:N0} bytes transferred", "{0:N0} bytes transferidos");
        public static string FileExists => Pick("This name already exists. Choose a new name.", "Este nome já existe. Escolha outro nome.");
        public static string FileDenied => Pick("The phone could not complete the request. Check access to the shared folder.", "O celular não conseguiu concluir o pedido. Confira o acesso à pasta compartilhada.");
        public static string ConfirmUpload => Pick("Send “{0}” to {1}?\n\n{2}", "Enviar “{0}” para {1}?\n\n{2}");
        public static string ConfirmFolder => Pick("Create “{0}” on {1}?\n\n{2}", "Criar a pasta “{0}” em {1}?\n\n{2}");
        public static string Created => Pick("Folder created.", "Pasta criada.");
        public static string Sent => Pick("File saved on the phone.", "Arquivo salvo no celular.");
        public static string SavedFile => Pick("File saved on the PC.", "Arquivo salvo no PC.");
    }
}
