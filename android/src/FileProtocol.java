package org.audiohub.files;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.List;

/** One request per paired, authenticated RFCOMM connection. */
final class FileProtocol {
    static final int BLOCK = 32768;
    static final int LIMIT = 20000;
    static final class Entry {
        final String name;
        final boolean folder;
        final long size;
        Entry(String name, boolean folder, long size) {
            this.name = name; this.folder = folder; this.size = size;
        }
    }

    interface Tree {
        List<Entry> list(String[] path) throws IOException;
        InputStream read(String[] path) throws IOException;
        OutputStream create(String[] path) throws IOException;
        void discardPartial();
        void mkdir(String[] path) throws IOException;
    }
    static final class Exists extends IOException { }

    static boolean valid(String name) {
        if (name == null || name.trim().isEmpty() || name.length() > 255 ||
            name.equals(".") || name.equals("..") || name.indexOf('/') >= 0 || name.indexOf('\\') >= 0) return false;
        for (int i = 0; i < name.length(); i++) if (Character.isISOControl(name.charAt(i))) return false;
        return true;
    }

    static void serve(InputStream raw, OutputStream sink, Tree tree) throws IOException {
        DataInputStream input = new DataInputStream(new BufferedInputStream(raw, BLOCK));
        DataOutputStream output = new DataOutputStream(new BufferedOutputStream(sink, BLOCK));
        if (input.readInt() != 0x41484631) throw new IOException();
        int op = input.readUnsignedByte();
        int depth = input.readUnsignedShort();
        if (depth > 128 || (depth == 0 && op != 1)) throw new IOException();
        String[] path = new String[depth];
        for (int i = 0; i < depth; i++) {
            int len = input.readUnsignedShort();
            if (len < 1 || len > 1024) throw new IOException();
            byte[] bytes = new byte[len];
            input.readFully(bytes);
            String part = new String(bytes, StandardCharsets.UTF_8);
            if (!valid(part) || !java.util.Arrays.equals(bytes, part.getBytes(StandardCharsets.UTF_8))) throw new IOException();
            path[i] = part;
        }
        boolean started = false;
        try {
            if (op == 1) {
                List<Entry> items = tree.list(path);
                if (items.size() > LIMIT) throw new IOException();
                started = true;
                output.writeByte(0);
                output.writeInt(items.size());
                for (Entry entry : items) {
                    byte[] name = entry.name.getBytes(StandardCharsets.UTF_8);
                    output.writeByte(entry.folder ? 1 : 0);
                    output.writeShort(name.length);
                    output.write(name);
                    output.writeLong(entry.size);
                }
            } else if (op == 2) {
                try (InputStream source = tree.read(path)) {
                    started = true;
                    output.writeByte(0);
                    byte[] data = new byte[BLOCK];
                    int size;
                    while ((size = source.read(data)) != -1) {
                        if (size == 0) continue;
                        output.writeInt(size);
                        output.write(data, 0, size);
                    }
                    output.writeInt(0);
                    output.writeByte(0);
                }
            } else if (op == 3) {
                boolean complete = false;
                try {
                    try (OutputStream dest = tree.create(path)) {
                        started = true;
                        output.writeByte(0);
                        output.flush();
                        byte[] data = new byte[BLOCK];
                        for (;;) {
                            int size = input.readInt();
                            if (size == 0) break;
                            if (size < 0 || size > BLOCK) throw new IOException();
                            input.readFully(data, 0, size);
                            dest.write(data, 0, size);
                        }
                    }
                    complete = true;
                } finally {
                    if (!complete) tree.discardPartial();
                }
                output.writeByte(0);
            } else if (op == 4) {
                tree.mkdir(path);
                output.writeByte(0);
            } else throw new IOException();
            output.flush();
        } catch (IOException | RuntimeException error) {
            if (!started) {
                output.writeByte(error instanceof Exists ? 2 : 1);
                output.flush();
            }
            throw error;
        }
    }
}
