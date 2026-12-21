package org.audiohub.files;

import android.Manifest;
import android.app.Activity;
import android.bluetooth.*;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.*;
import android.provider.DocumentsContract;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.util.*;

public final class MainActivity extends Activity {
    private static final UUID PROFILE = UUID.fromString("c461aea7-b0ab-44aa-b16a-ff0972d72733");
    private final List<BluetoothDevice> devices = new ArrayList<>();
    private final boolean pt = "pt".equals(Locale.getDefault().getLanguage());
    private BluetoothAdapter adapter;
    private Spinner computers;
    private Button access, choose, toggle;
    private TextView folderName, status;
    private Uri tree;
    private volatile Session current;

    private String t(String en, String br) { return pt ? br : en; }
    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    private TextView label(LinearLayout parent, String text, int size, boolean bold) {
        TextView v = new TextView(this);
        v.setText(text);
        v.setTextSize(size);
        v.setTextColor(bold ? 0xff192237 : 0xff47556e);
        if (bold) v.setTypeface(Typeface.DEFAULT_BOLD);
        v.setPadding(0,dp(10),0,dp(6));
        parent.addView(v);
        return v;
    }

    private Button action(LinearLayout parent, String text, boolean primary) {
        Button b = new Button(this);
        b.setText(text);
        b.setAllCaps(false);
        b.setTextColor(primary ? 0xffffffff : 0xff4538ba);
        GradientDrawable shape = new GradientDrawable();
        shape.setCornerRadius(dp(13));
        shape.setColor(primary ? 0xff5145cf : 0xffe9e6ff);
        b.setBackground(shape);
        LinearLayout.LayoutParams layout = new LinearLayout.LayoutParams(-1, -2);
        layout.topMargin = dp(9);
        b.setPadding(dp(12),dp(13),dp(12),dp(13));
        parent.addView(b, layout);
        return b;
    }

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        BluetoothManager manager = getSystemService(BluetoothManager.class);
        adapter = manager == null ? null : manager.getAdapter();
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(0xfff5f6fb);
        LinearLayout body = new LinearLayout(this);
        body.setOrientation(LinearLayout.VERTICAL);
        body.setPadding(dp(23),dp(25),dp(23),dp(24));
        scroll.addView(body);
        if (Build.VERSION.SDK_INT >= 30) {
            scroll.setOnApplyWindowInsetsListener((v, insets) -> {
                android.graphics.Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                v.setPadding(bars.left, bars.top, bars.right, bars.bottom);
                return insets;
            });
        }
        label(body,"AudioHub Files",28,true);
        label(body,t("Share one folder with a paired computer over Bluetooth. The computer can read files and create new files and folders.",
                "Compartilhe uma pasta por Bluetooth com um computador pareado. O computador pode ler arquivos e criar arquivos e pastas."),15,false);
        label(body,t("1   Paired computer","1   Computador pareado"),17,true);
        computers = new Spinner(this);
        body.addView(computers, new LinearLayout.LayoutParams(-1,dp(54)));
        access = action(body,t("Show paired devices","Mostrar dispositivos pareados"),false);
        access.setOnClickListener(v -> requestDevices());
        label(body,t("2   Folder on this phone","2   Pasta neste celular"),17,true);
        folderName = label(body,t("Choose a subfolder that contains only files you want to share.",
                "Escolha uma subpasta que contenha apenas arquivos que deseja compartilhar."),14,false);
        choose = action(body,t("Choose folder","Escolher pasta"),false);
        choose.setOnClickListener(v -> {
            Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE);
            picker.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
            try { startActivityForResult(picker, 8); } catch (RuntimeException e) { showError(); }
        });
        label(body,t("3   Share while this screen is open","3   Compartilhar com esta tela aberta"),17,true);
        toggle = action(body,"",true);
        toggle.setOnClickListener(v -> { if (current == null) startSharing(); else stopSharing(); });
        status = label(body,"",15,true);
        label(body,t("Keep this app in the foreground. On the PC choose Phone files, then Browse. Leaving this screen ends access.",
                "Mantenha o app aberto em primeiro plano. No PC, clique em Arquivos do celular e depois em Explorar. Sair desta tela encerra o acesso."),14,false);
        setContentView(scroll);
        updateControls();
        if (permitted()) listDevices();
    }

    private boolean permitted() {
        return Build.VERSION.SDK_INT < 31 || checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED;
    }

    private void requestDevices() {
        if (permitted()) listDevices();
        else requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT},7);
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] grants) {
        super.onRequestPermissionsResult(code, permissions, grants);
        if (code == 7 && permitted()) listDevices();
        else status.setText(t("Allow Nearby devices to choose the PC.", "Permita Dispositivos próximos para escolher o PC."));
    }

    private void listDevices() {
        devices.clear();
        List<String> names = new ArrayList<>();
        names.add(t("Select your PC","Selecione o PC"));
        try {
            if (adapter != null && adapter.isEnabled()) {
                for (BluetoothDevice device : adapter.getBondedDevices()) {
                    String name = device.getName();
                    String address = device.getAddress();
                    names.add((name == null ? "Bluetooth" : name) + "  ·  " + address.substring(address.length()-5));
                    devices.add(device);
                }
            }
            status.setText(devices.isEmpty() ? t("Turn on Bluetooth and pair your PC.","Ligue o Bluetooth e pareie o PC.") : "");
        } catch (Exception e) { showError(); }
        ArrayAdapter<String> model = new ArrayAdapter<>(this,android.R.layout.simple_spinner_item,names);
        model.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        computers.setAdapter(model);
    }

    @Override protected void onActivityResult(int code, int result, Intent data) {
        super.onActivityResult(code, result, data);
        if (code != 8 || result != RESULT_OK || data == null || data.getData() == null) return;
        int record = Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION;
        if ((data.getFlags() & record) != record) { showError(); return; }
        Uri chosen = data.getData();
        try {
            Uri document = DocumentsContract.buildDocumentUriUsingTree(chosen,DocumentsContract.getTreeDocumentId(chosen));
            try (Cursor row = getContentResolver().query(document,
                    new String[]{DocumentsContract.Document.COLUMN_DISPLAY_NAME},null,null,null)) {
                if (row == null || !row.moveToFirst()) throw new IOException();
                folderName.setText(row.getString(0));
                tree = chosen;
                status.setText("");
            }
        } catch (Exception e) { showError(); }
    }

    private void updateControls() {
        boolean active = current != null;
        access.setEnabled(!active); choose.setEnabled(!active); computers.setEnabled(!active);
        toggle.setText(active ? t("Stop sharing","Parar de compartilhar") : t("Start sharing","Iniciar compartilhamento"));
        if (active) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    }

    private void showError() {
        status.setText(t("Check Bluetooth, permissions and the selected folder.", "Confira o Bluetooth, as permissões e a pasta selecionada."));
    }

    private void startSharing() {
        int index = computers.getSelectedItemPosition() - 1;
        if (tree == null || index < 0 || index >= devices.size() || !permitted()) {
            status.setText(t("Select a paired PC and a folder first.", "Selecione um PC pareado e uma pasta primeiro."));
            return;
        }
        current = new Session(devices.get(index), tree);
        updateControls();
        status.setText(t("Starting…","Iniciando…"));
        current.start();
    }

    private void stopSharing() {
        Session old = current;
        current = null;
        if (old != null) {
            old.close();
            updateControls();
            status.setText(t("Sharing stopped.","Compartilhamento encerrado."));
        }
    }

    @Override protected void onStop() { stopSharing(); super.onStop(); }

    private final class Session extends Thread {
        final BluetoothDevice allowed;
        final Uri root;
        volatile BluetoothServerSocket server;
        volatile BluetoothSocket connection;
        Session(BluetoothDevice peer, Uri folder) { allowed = peer; root = folder; }
        void close() {
            try { BluetoothServerSocket s=server; if (s!=null) s.close(); } catch (IOException ignored) { }
            try { BluetoothSocket c=connection; if (c!=null) c.close(); } catch (IOException ignored) { }
        }
        void notifyStatus(String text) {
            runOnUiThread(() -> { if (current == this) status.setText(text); });
        }
        @Override public void run() {
            try {
                server = adapter.listenUsingRfcommWithServiceRecord("AudioHub Files",PROFILE);
                notifyStatus(t("Sharing. Select Browse on the PC.","Compartilhando. Clique em Explorar no PC."));
                while (current == this) {
                    try (BluetoothSocket socket = server.accept()) {
                        connection = socket;
                        if (current != this || !allowed.equals(socket.getRemoteDevice()) ||
                            allowed.getBondState() != BluetoothDevice.BOND_BONDED) continue;
                        try {
                            FileProtocol.serve(socket.getInputStream(),socket.getOutputStream(),new SharedFolder(getContentResolver(),root));
                            notifyStatus(t("Ready for the next request.","Pronto para a próxima solicitação."));
                        } catch (Exception e) {
                            notifyStatus(t("Request interrupted or refused.","Solicitação interrompida ou recusada."));
                        }
                    } finally { connection = null; }
                }
            } catch (Exception e) {
                runOnUiThread(() -> { if (current == this) { stopSharing(); showError(); } });
            } finally { close(); }
        }
    }
}
