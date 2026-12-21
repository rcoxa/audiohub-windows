package org.audiohub.files;

import java.io.*;
import java.util.*;

// Used with the Windows test client's redirected streams. No phone or network.
public final class Peer implements FileProtocol.Tree {
    static final String NAME = "ação.txt";
    static byte[] bytes() {
        byte[] data = new byte[129411];
        for (int i=0; i<data.length; i++) data[i]=(byte)(i%251);
        return data;
    }
    boolean discarded;
    @Override public List<FileProtocol.Entry> list(String[] path) {
        if (path.length != 0) throw new AssertionError();
        return Arrays.asList(new FileProtocol.Entry(NAME,false,bytes().length),
            new FileProtocol.Entry("folder",true,0));
    }
    @Override public InputStream read(String[] path) {
        if (!Arrays.equals(path,new String[]{NAME})) throw new AssertionError();
        return new ByteArrayInputStream(bytes());
    }
    @Override public OutputStream create(String[] path) throws IOException {
        if (path.length==1 && path[0].equals(NAME)) throw new FileProtocol.Exists();
        if (!Arrays.equals(path,new String[]{"folder",NAME})) throw new AssertionError();
        return new ByteArrayOutputStream() {
            @Override public void close() {
                if (!Arrays.equals(toByteArray(),bytes())) throw new AssertionError();
            }
        };
    }
    @Override public void discardPartial() { discarded=true; }
    @Override public void mkdir(String[] path) {
        if (!Arrays.equals(path,new String[]{"folder"})) throw new AssertionError();
    }

    public static void main(String[] args) throws Exception {
        if (FileProtocol.valid("..") || FileProtocol.valid("a/b") || FileProtocol.valid("a\\b")) throw new AssertionError();
        Peer test = new Peer();
        try { FileProtocol.serve(System.in,System.out,test); }
        catch (FileProtocol.Exists e) { if (!test.discarded) throw e; }
    }
}
