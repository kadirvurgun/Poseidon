# UX feedback bundle — 21.12.2026 (UXF-01..06)

Kaynak: kullanıcının 21.12.2026 sohbet mesajı (PO UAT geri bildirimi, https://poseidon.13-49-27-245.sslip.io). Dal: `feature/ux-feedback-20261221` (taban `feature/product-ux-20261211` @ bd7b57a5).

Kullanıcı sözleri (özet): "tüm ekranlarda grid detay işlem butonları istiyorum".

| ID | Kapsam | Kabul |
|---|---|---|
| UXF-01 | POSEIDON Copilot cevap vermiyor; her ekranda sağda açılıp kapanan sohbet paneli, beklerken AI simgesi, çok turlu sohbet | Admin UAT'ta soru sorar, AI simgesi görünür, cevap gelir; panel her sayfada açılır/kapanır; sohbet geçmişi oturum boyunca durur |
| UXF-02 | Özet/metin tanım alanlarında TR/EN karşılığı; yanında "AI ile çevir" düğmesi doğrudan EN üretir; bir parametreye bağlı | Parametre açıkken düğme görünür ve EN alanını doldurur; kapalıyken görünmez |
| UXF-03 | Parametreler ekranı: gruplar combobox ile seçilir, ad/açıklama TR, varsayılan değerler dolu, kullanıcı değiştirebilir; `/app/tenant-configuration/schedule` admin tanım yapabilmeli | Admin her parametreyi görür, varsayılanı görür, değiştirip kaydeder; schedule ekranında yeni/düzenle/sil çalışır |
| UXF-04 | Şirket kuralları grid + yeni/düzenle ekranı; Marka ve görünüm: şirket adı çalışmalı, logo yükleme kapalı (daraltılmış) gelmeli ve boyutlar yazmalı | Grid + form; şirket adı kaydedilip üst çubukta görünür; logo bölümü katlanmış, önerilen boyut/biçim/limit yazılı |
| UXF-05 | Entegrasyonlar: profil tanımı, gridde görünür, görüntüle/yeni/düzenle/sil; gerçek bağlantı (test et) | Grid CRUD + bağlantı testi gerçek HTTP; Nozzle entegrasyon işleriyle uyumlu |
| UXF-06 | Kullanım sağlığı boş/anlamsız ekran düzeltilmeli; İş akışı ve onaylar grid + detay + işlem | Anlamlı TR metin, veri yoksa yol gösteren boş durum; iş akışı tanımları grid CRUD |

Doğrulama durumu: AUTHORED_UNVERIFIED until the bundle gate.
