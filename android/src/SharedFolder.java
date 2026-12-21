package org.audiohub.files;

import android.content.ContentResolver;
import android.database.Cursor;
import android.net.Uri;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;
import android.webkit.MimeTypeMap;
import java.io.*;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

// Resolve only children actually returned by the selected document provider.
// The PC never supplies a URI, a filesystem path or a document ID.
final class SharedFolder implements FileProtocol.Tree {
    private final ContentResolver resolver;
    private final Uri root;
    private Uri partial;
    SharedFolder(ContentResolver resolver, Uri root) { this.resolver = resolver; this.root = root; }

    private static final String[] COLUMNS = { Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME,
        Document.COLUMN_MIME_TYPE, Document.COLUMN_SIZE };

    private Cursor children(String parent) throws IOException {
        Cursor rows = resolver.query(DocumentsContract.buildChildDocumentsUriUsingTree(root, parent),
            COLUMNS, null, null, null);
        if (rows == null) throw new IOException();
        return rows;
    }

    private String child(String parent, String name, boolean create, boolean directory) throws IOException {
        String match = null;
        try (Cursor rows = children(parent)) {
            while (rows.moveToNext()) {
                if (!name.equals(rows.getString(1))) continue;
                if (create) throw new FileProtocol.Exists();
                if (match != null || directory != Document.MIME_TYPE_DIR.equals(rows.getString(2))) throw new IOException();
                match = rows.getString(0);
            }
        }
        if (match == null && !create) throw new FileNotFoundException();
        return match;
    }

    private String folder(String[] path, int count) throws IOException {
        String id = DocumentsContract.getTreeDocumentId(root);
        for (int i = 0; i < count; i++) id = child(id, path[i], false, true);
        return id;
    }

    public List<FileProtocol.Entry> list(String[] path) throws IOException {
        List<FileProtocol.Entry> items = new ArrayList<>();
        try (Cursor rows = children(folder(path, path.length))) {
            while (rows.moveToNext()) {
                String name = rows.getString(1);
                if (!FileProtocol.valid(name)) continue;
                if (items.size() == FileProtocol.LIMIT) throw new IOException();
                items.add(new FileProtocol.Entry(name, Document.MIME_TYPE_DIR.equals(rows.getString(2)),
                        rows.isNull(3) ? -1 : rows.getLong(3)));
            }
        }
        return items;
    }

    public InputStream read(String[] path) throws IOException {
        int n = path.length - 1;
        String id = child(folder(path, n), path[n], false, false);
        InputStream result = resolver.openInputStream(DocumentsContract.buildDocumentUriUsingTree(root, id));
        if (result == null) throw new IOException();
        return result;
    }

    private Uri newDocument(String[] path, String mime) throws IOException {
        int n = path.length - 1;
        String parent = folder(path, n);
        child(parent, path[n], true, false);
        Uri result = DocumentsContract.createDocument(resolver, DocumentsContract.buildDocumentUriUsingTree(root, parent), mime, path[n]);
        if (result == null) throw new IOException();
        return result;
    }

    public OutputStream create(String[] path) throws IOException {
        String file = path[path.length - 1];
        int dot = file.lastIndexOf('.');
        String mime = dot < 0 ? null : MimeTypeMap.getSingleton().getMimeTypeFromExtension(file.substring(dot + 1).toLowerCase(Locale.ROOT));
        partial = newDocument(path, mime == null ? "application/octet-stream" : mime);
        OutputStream result = resolver.openOutputStream(partial, "w");
        if (result == null) throw new IOException();
        return result;
    }

    public void discardPartial() {
        if (partial != null) try { DocumentsContract.deleteDocument(resolver, partial); } catch (Exception ignored) { }
        partial = null;
    }

    public void mkdir(String[] path) throws IOException { newDocument(path, Document.MIME_TYPE_DIR); }
}
