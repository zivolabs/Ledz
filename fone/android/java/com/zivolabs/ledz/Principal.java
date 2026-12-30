// SPDX-License-Identifier: GPL-2.0-only
// A aplicação do Android: mostra a página que o ledz serve e guarda a ligação ao PC.
// Se o endereço do PC mudar, procura-o na rede de casa. Não fala com mais ninguém.
package com.zivolabs.ledz;

import android.annotation.SuppressLint;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.res.ColorStateList;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.provider.MediaStore;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.ValueCallback;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.io.InputStream;
import java.io.RandomAccessFile;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.net.URL;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;

public class Principal extends Activity {
    static final int PORTA = 47810;

    SharedPreferences guardado;
    WebView pagina;
    LinearLayout aviso;
    TextView titulo, texto;
    Button botao;
    String endereco, chave;
    boolean procurando, aberta, naTela;
    int vezes, quedas;

    @Override
    protected void onCreate(Bundle estado) {
        super.onCreate(estado);
        guardado = getSharedPreferences("pc", MODE_PRIVATE);
        endereco = guardado.getString("endereco", null);
        chave = guardado.getString("chave", null);
        deFabrica();
        montar();
        if (!ligacaoNova(getIntent())) procurar();
    }

    @Override
    protected void onNewIntent(Intent i) {
        super.onNewIntent(i);
        ligacaoNova(i);
    }

    // A ligação que veio dentro do APK baixado da página. Cada chave só se aproveita uma vez, para
    // "Desligar este telefone" não voltar a ligar sozinho.
    void deFabrica() {
        String l = noApk(getPackageCodePath());
        if (l == null) return;
        String[] p = l.split("/");
        if (p.length != 2 || !redeDeCasa(p[0]) || !p[1].matches("[0-9a-f]{32}") || p[1].equals(guardado.getString("lida", null))) return;
        endereco = p[0];
        chave = p[1];
        guardado.edit().putString("endereco", endereco).putString("chave", chave).putString("lida", chave).apply();
    }

    // O ledz junta-a ao bloco de assinaturas (WithLink, em src/Phone.cs).
    static String noApk(String caminho) {
        try (RandomAccessFile f = new RandomAccessFile(caminho, "r")) {
            byte[] fim = new byte[(int) Math.min(f.length(), 65557)];
            f.seek(f.length() - fim.length);
            f.readFully(fim);
            ByteBuffer b = ByteBuffer.wrap(fim).order(ByteOrder.LITTLE_ENDIAN);
            int e = fim.length - 22;
            while (e >= 0 && b.getInt(e) != 0x06054b50) e--;
            if (e < 0) return null;
            int dir = b.getInt(e + 16);
            byte[] pe = new byte[24];
            f.seek(dir - 24);
            f.readFully(pe);
            long n = ByteBuffer.wrap(pe).order(ByteOrder.LITTLE_ENDIAN).getLong(0);
            if (!"APK Sig Block 42".equals(new String(pe, 8, 16, "US-ASCII")) || n < 24 || n > 1 << 20) return null;
            byte[] d = new byte[(int) n - 24];
            f.seek(dir - n);
            f.readFully(d);
            b = ByteBuffer.wrap(d).order(ByteOrder.LITTLE_ENDIAN);
            while (b.remaining() >= 12) {
                long t = b.getLong();
                if (t < 4 || t > b.remaining()) return null;
                if (b.getInt() == 0x7a64656c) return new String(d, b.position(), (int) t - 4, "US-ASCII");
                b.position(b.position() + (int) t - 4);
            }
        } catch (Exception e) {
            // sem ligação dentro: segue como antes
        }
        return null;
    }

    // ledz://192.168.1.23:47810/chave, vindo do botão da página.
    boolean ligacaoNova(Intent i) {
        Uri u = i == null ? null : i.getData();
        if (u == null || !"ledz".equals(u.getScheme()) || u.getHost() == null || u.getPath() == null) return false;
        String k = u.getPath().replace("/", "");
        if (!redeDeCasa(u.getHost()) || !k.matches("[0-9a-f]{32}")) return false;
        endereco = u.getHost();
        chave = k;
        aberta = false;
        procurar();
        return true;
    }

    static boolean redeDeCasa(String ip) {
        return ip.matches("(10|127)(\\.\\d{1,3}){3}|192\\.168(\\.\\d{1,3}){2}|172\\.(1[6-9]|2\\d|3[01])(\\.\\d{1,3}){2}");
    }

    // ---- ecrã

    int dp(int v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    TextView linha(float tamanho, int cor, int margem) {
        TextView t = new TextView(this);
        t.setTextSize(tamanho);
        t.setTextColor(cor);
        t.setGravity(Gravity.CENTER);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        p.topMargin = dp(margem);
        aviso.addView(t, p);
        return t;
    }

    @SuppressLint("SetJavaScriptEnabled")
    void montar() {
        FrameLayout tudo = new FrameLayout(this);
        pagina = new WebView(this);
        pagina.setBackgroundColor(0xff0f0f10);
        WebSettings s = pagina.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setUserAgentString(s.getUserAgentString() + " ledzApp/1");
        pagina.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView w, String url) {
                Uri u = Uri.parse(url);
                if ("ledz".equals(u.getScheme())) {
                    aberta = false;
                    if ("esquecer".equals(u.getSchemeSpecificPart())) esquecer(); else procurar(); // a página perdeu o PC
                    return true;
                }
                return !("http".equals(u.getScheme()) && endereco != null && endereco.equals(u.getHost()) && u.getPort() == PORTA);
            }

            // O Android fechou o processo do 3D (falta de memória ou falha): sem isto, fechava a aplicação toda.
            // Não está no android.jar 23 usado para compilar, por isso não leva @Override.
            public boolean onRenderProcessGone(WebView w, RenderProcessGoneDetail d) {
                aberta = false;
                ((ViewGroup) w.getParent()).removeView(w);
                w.destroy();
                montar();
                if (++quedas > 3) mostrar(R.string.nada_titulo, R.string.nada, R.string.de_novo);   // não ficar às voltas
                else if (naTela) procurar();
                return true;
            }

            @Override
            public void onReceivedError(WebView w, WebResourceRequest r, WebResourceError e) {
                if (r.isForMainFrame()) falhou();
            }
        });
        tudo.addView(pagina);

        aviso = new LinearLayout(this);
        aviso.setOrientation(LinearLayout.VERTICAL);
        aviso.setGravity(Gravity.CENTER);
        aviso.setPadding(dp(32), dp(32), dp(32), dp(32));
        aviso.setBackgroundColor(0xff0f0f10);
        aviso.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        titulo = linha(24, 0xffededed, 0);
        texto = linha(16, 0xffa1a1a6, 12);
        botao = new Button(this);
        botao.setAllCaps(false);
        botao.setTextSize(16);
        botao.setTextColor(0xff0f0f10);
        botao.setPadding(dp(24), 0, dp(24), 0);
        botao.setMinHeight(dp(48));
        botao.setStateListAnimator(null);
        GradientDrawable forma = new GradientDrawable();
        forma.setColor(0xffededed);
        forma.setCornerRadius(dp(8));
        botao.setBackground(new RippleDrawable(ColorStateList.valueOf(0x33000000), forma, null));
        botao.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) { if (chave == null) camera(); else procurar(); }
        });
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        p.topMargin = dp(24);
        aviso.addView(botao, p);
        tudo.addView(aviso);
        setContentView(tudo);
    }

    void mostrar(int t, int x, int b) {
        if (!getString(t).contentEquals(titulo.getText())) {   // repetir faria o leitor de tela falar outra vez
            titulo.setText(t);
            texto.setText(x);
        }
        if (b != 0) botao.setText(b);
        botao.setVisibility(b != 0 ? View.VISIBLE : View.GONE);
        aviso.setVisibility(View.VISIBLE);
    }

    // A câmera do telefone já lê o código e abre a página do ledz.
    void camera() {
        try { startActivity(new Intent(MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA)); }
        catch (ActivityNotFoundException e) { botao.setVisibility(View.GONE); }
    }

    // Dentro de um menu, "voltar" sai do menu; só depois sai da aplicação.
    @Override
    public void onBackPressed() {
        if (!aberta) { super.onBackPressed(); return; }
        pagina.evaluateJavascript("!!(window.voltar&&voltar())", new ValueCallback<String>() {
            @Override
            public void onReceiveValue(String v) { if (!"true".equals(v)) moveTaskToBack(true); }
        });
    }

    @Override
    protected void onResume() {
        super.onResume();
        naTela = true;
        pagina.onResume();
        if (!aberta && chave != null) procurar();
    }

    @Override
    protected void onPause() {
        naTela = false;
        aviso.removeCallbacks(outraVez);
        pagina.onPause();   // sem isto, o 3D continuava a gastar bateria
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        pagina.destroy();
        super.onDestroy();
    }

    void esquecer() {
        guardado.edit().remove("endereco").remove("chave").apply();
        endereco = chave = null;
        pagina.loadUrl("about:blank");
        aberta = false;
        mostrar(R.string.sem_pc_titulo, R.string.sem_pc, R.string.camera);
    }

    // ---- procurar o PC

    // Sem o PC à vista, continua a tentar sozinha enquanto a aplicação estiver na tela.
    final Runnable outraVez = new Runnable() {
        @Override
        public void run() { procurar(true); }
    };

    void procurar() { procurar(false); }

    void procurar(boolean quieto) {
        aviso.removeCallbacks(outraVez);
        if (chave == null) { mostrar(R.string.sem_pc_titulo, R.string.sem_pc, R.string.camera); return; }
        if (!quieto) { vezes = 0; mostrar(R.string.procurando_titulo, R.string.procurando, 0); }
        if (procurando) return;
        procurando = true;
        pagina.loadUrl("about:blank");   // parar o 3D: não se vê e atrasa a procura
        final String antes = endereco, k = chave;
        final boolean tudo = vezes++ % 4 == 0;   // a rede inteira só de vez em quando
        new Thread() {
            @Override
            public void run() {
                final String pc = antes != null && confirma(antes, k, 1500) ? antes : tudo ? varrer(k) : null;
                runOnUiThread(new Runnable() {
                    @Override
                    public void run() {
                        procurando = false;
                        if (isDestroyed()) return;
                        if (!k.equals(chave)) { procurar(); return; }   // leram outro código entretanto
                        if (pc == null) { falhou(); return; }
                        endereco = pc;
                        guardado.edit().putString("endereco", endereco).putString("chave", chave).apply();
                        aberta = true;
                        aviso.setVisibility(View.GONE);
                        pagina.loadUrl("http://" + endereco + ":" + PORTA + "/#" + chave);
                    }
                });
            }
        }.start();
    }

    void falhou() {
        aberta = false;
        mostrar(R.string.nada_titulo, R.string.nada, R.string.de_novo);
        aviso.removeCallbacks(outraVez);
        if (naTela) aviso.postDelayed(outraVez, 3000);
    }

    // Todos os endereços vizinhos do telefone na rede de casa. Devolve o do PC, ou null.
    static String varrer(final String k) {
        final AtomicReference<String> achado = new AtomicReference<String>();
        ExecutorService fila = Executors.newFixedThreadPool(48);
        try {
            List<String> meus = new ArrayList<String>();
            for (NetworkInterface n : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                // Só Wi-Fi ou cabo: nunca varrer a rede da operadora.
                if (!n.isUp() || !n.getName().matches("(wlan|eth)\\d+")) continue;
                for (InterfaceAddress a : n.getInterfaceAddresses())
                    if (a.getAddress() instanceof Inet4Address && redeDeCasa(a.getAddress().getHostAddress())) meus.add(a.getAddress().getHostAddress());
            }
            Set<String> vistas = new HashSet<String>();   // Wi-Fi e cabo na mesma rede: uma vez chega
            for (String eu : meus) {
                String base = eu.substring(0, eu.lastIndexOf('.') + 1);
                if (!vistas.add(base)) continue;
                for (int i = 1; i < 255; i++) {
                    final String ip = base + i;
                    if (meus.contains(ip)) continue;
                    fila.execute(new Runnable() {
                        @Override
                        public void run() {
                            if (achado.get() == null && confirma(ip, k, 1500)) achado.compareAndSet(null, ip);
                        }
                    });
                }
            }
            fila.shutdown();
            for (int i = 0; i < 200 && achado.get() == null && !fila.awaitTermination(100, TimeUnit.MILLISECONDS); i++) { }
        } catch (Exception e) {
            // sem rede: fica por achar
        }
        fila.shutdownNow();
        return achado.get();
    }

    // Antes de mandar a chave a um endereço, ele tem de provar que já a conhece.
    static boolean confirma(String ip, String k, int espera) {
        try {
            byte[] b = new byte[16];
            new SecureRandom().nextBytes(b);
            String n = hex(b), r = pedir(ip, "/ola?" + n, 64, espera);
            Mac m = Mac.getInstance("HmacSHA256");
            m.init(new SecretKeySpec(k.getBytes("US-ASCII"), "HmacSHA256"));
            return r != null && MessageDigest.isEqual(r.getBytes("US-ASCII"), hex(m.doFinal(n.getBytes("US-ASCII"))).getBytes("US-ASCII"));
        } catch (Exception e) {
            return false;
        }
    }

    // O texto da resposta, se tiver o tamanho certo; senão, null.
    static String pedir(String ip, String caminho, int tamanho, int espera) {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL("http://" + ip + ":" + PORTA + caminho).openConnection();
            c.setConnectTimeout(espera);
            c.setReadTimeout(espera);
            c.setInstanceFollowRedirects(false);
            c.setUseCaches(false);
            if (c.getResponseCode() != 200) return null;
            byte[] r = new byte[tamanho];
            int tem = 0;
            InputStream s = c.getInputStream();
            for (int l; tem < tamanho && (l = s.read(r, tem, tamanho - tem)) > 0; ) tem += l;
            return tem == tamanho ? new String(r, "US-ASCII") : null;
        } catch (Exception e) {
            return null;
        } finally {
            if (c != null) c.disconnect();
        }
    }

    static String hex(byte[] b) {
        StringBuilder s = new StringBuilder();
        for (byte x : b) s.append(Character.forDigit(x >> 4 & 15, 16)).append(Character.forDigit(x & 15, 16));
        return s.toString();
    }
}
