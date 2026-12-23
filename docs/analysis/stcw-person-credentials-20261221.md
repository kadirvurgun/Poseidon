# STCW / personel belgesi kişiye bağlama — PO geri bildirimi 19.12.2026

Kaynak: PO e-postası (20.12.2026) ve ekleri. Yeni iki doküman kaynak sistemine işlendi
(`docs/sources/2026-12-19/po-manifest.json`, `active.json › po_supplements`):

| Kimlik | Doküman | Rol |
| --- | --- | --- |
| PO-20261219-01 | POSEIDON – Personel belge (STCW) uyum analizi | Uygulamanın 53.01 §11 / 52.01 §12, §58'den sapmaları (13), ek maddeler A–D, arayüz hataları E1–E3, PO cevapları |
| PO-20261219-02 | POSEIDON – Kişi bazlı belge (STCW) yönetimi değişiklik analizi (opsiyonel) | Seçenek A (kişi bazlı tek kaynak), katalog alanları, uyarı kademeleri, römorkör rotasyonu, geçiş planı, kabul kriterleri, PO cevapları |

Eklerdeki 52.01, 53.01 ve 58.04 dosyaları 15.11 setindekilerle bayt bayt aynıdır (SHA256 eşleşir); tekrar eklenmedi.
Sorgu: `py scripts/query_sources.py "ifade"` artık iki PO dokümanını da döndürür.

## PO kararları (dokümanlardaki açık soru cevapları)

- Gemi kartındaki "sertifika beyanı" bir **sapmadır** (ara çözüm değil). Belge kişiye bağlanır.
- Yasal kontrol **atlanamaz**; varsayılan uygunluk modu uyarı (Advisory) kalır ama yasal kontroller bu moddan çıkar.
- 7 gün kademesinde **DPA ve filo müdürü ikisi de** bilgilendirilir.
- 7 gün ve bitiş günü kademeleri **tüm belge türlerinde** geçerlidir.
- Pozisyon tanımındaki "Gerekli sertifikalar" **matrise bağlanır** (katalog kodu, varsayılan gereksinim).
- E-posta özeti **haftalık**.
- Belge doğrulama yetkisi: **İK ve crewing** (kaptan değil).
- Kişi kendi belgesini **mobilden beyan edebilir**; doğrulamayı İK yapar.
- Katalog ilk içeriği idarenin belge türleri listesinden alınır (aday içerik; dört göz yayını olmadan etkin değildir).
- Gemiden uzak kalınca yeniden tanıtım süresi **şirket kuralı** (tenant parametresi) olarak tanımlanır.

## Paketler

Sıra uyum analizinin "Önerilen düzeltme sırası"nı izler. Her paket: kaynak, kabul vakaları, test.

### STCW-01 Kişi bazlı belge (sapma 1, 4, 5; opsiyonel "Kişi belgesi")
Kaynak: 53.01 §11 (S03-010, ANALYSIS53-R10), §24; PO-20261219-01 #1, #4, #5; PO-20261219-02 "Veri modeli".
- `Credential` kişiye aittir: `PersonId` zorunlu ve değişmez (mevcut guard). `VesselId`/`AssignmentId` yalnız "kayıt bağlamı" olarak nullable kalır; yeni kişi kayıtlarında boştur.
- Yeni uçlar `/api/v1/persons/{person}/credentials`: liste, taslak kaydet, gönder (submit), yenile (yeni kayıt + `SupersedesCredentialId`), geçmiş.
- Durum: `Draft → Submitted → (Verified | Rejected)`, yenilenen eski kayıt `Superseded`. Doğrulanmış/gönderilmiş kayıt yerinde değişmez.
- Gönderim kuralları (sunucu): tür, numara (veya yokluk nedeni), düzenleyen, düzenleme tarihi zorunlu; düzenleme tarihi bugünden sonra olamaz; süreli türde bitiş zorunlu ve düzenleme ≤ bitiş; endorsement bitişi ana belge bitişinden sonra olamaz; aynı kişide aynı tür+normalize numara varsa `DUPLICATE_REVIEW_REQUIRED`.
- Gemi/atama okuyucuları (uygunluk, planlama, gemi sertifika listesi, çevrimdışı kopya, uyum girdileri) belgeyi **kişiden** okur. Gemi kartındaki beyan formu kalkar, salt okunur "Belgeler (kişiden)" özeti ve "Kişi kartında aç" bağlantısı gelir.
- Doğrulama kişi belgesinde bir kez yapılır: taranmış dosya + beyan edenden farklı kişi + `crew.credential.verify` ve kiracı geneli İK/crewing yetkisi (gemi görevlendirmesi şartı kalkar).
- Veri taşıma: mevcut satırlar zaten `PersonId` taşır; aynı kişide aynı tür+numara kopyaları silinmez, okuma anında `DUPLICATE_REVIEW_REQUIRED` gösterilir (otomatik seçilmez).

### STCW-02 Belge türü kataloğu (sapma 3, 9; ek madde D)
Kaynak: 53.01 §9; PO-20261219-02 "Belge türü kataloğu".
- `CredentialType`: kod (değişmez), ad, grup (CoC, Endorsement, CoP, Sağlık, Kimlik/seyahat, Şirket eğitimi), STCW referansı, varsayılan geçerlilik (ay), süresiz olabilir mi, endorsement gerekli mi, uyarı kademeleri, yerine geçer listesi, durum. Taslak → İnceleme → Yayın (dört göz).
- Aday içerik STCW belge türleriyle Taslak olarak gelir; yayınlanmadan etkin değildir.
- Belge formunda tür katalogdan seçilir; matris gereksinimi ve pozisyondaki "Gerekli sertifikalar" katalog koduna bağlanır.

### STCW-03 Süre uyarısı ve bildirim (sapma 6; ek madde A, B)
Kaynak: 53.01 §14 (credential.notice_days), §26 alert_state; PO-20261219-02 "Süre takibi".
- `alert_state` = BLOCKING | REVIEW_REQUIRED | EXPIRED | DUE_SOON | NONE (+ rozet "Yenileme yaklaşıyor" / "Kritik").
- Günlük iş: belge türü kademeleri (varsayılan 90/60/30/7/0, tenant parametresi `credential.notice_days`) geçilince bir kez bildirim + görev; yeni sürüm doğrulanınca görev kapanır; istihdam bitince durur.
- Alıcılar: belge sahibi (hesabı bağlıysa), İK/crewing; 30 günde kişinin o anki ve planlı gemisinin kaptanı; 7 günde DPA ve filo müdürü. Haftalık e-posta özeti.
- Atamayla kesişme: belge planlı/süren atama bitmeden doluyorsa "Atama süresince doluyor".

### STCW-04 Atama kapısı ve römorkör rotasyonu (sapma 7, 11, 12; ek madde C)
Kaynak: 52.01 §12–13; 58.04 gerçekleşen olay kuralı; PO-20261219-02 "Atama, römorkör rotasyonu".
- Advisory modu yasal kontrolleri (STCW belgesi, sağlık) gevşetemez.
- Atama formunda kaydetmeden önce uygunluk özeti; gerekçe kodlarının Türkçe açıklaması.
- Gelecek tarihli gerçekleşen olay reddedilir.
- Römorkör: haftalık toplu plan (satır başına uygunluk), tek işlemle römorkörden römorköre geçiş, "bu römorkör ve tarih için uygun kişiler" filtresi.

### STCW-05 Tek atama kaydı (sapma 2) ve arayüz (13, E1–E3)
Kaynak: 52.01 §58, §12.
- Mürettebat listesi İK atamasının gemi görünümüne çevrilir; istihdamı olmayan mürettebat kartı `EMPLOYMENT_MISSING` ile işaretlenir.
- Menü: Mürettebat sertifikaları, eğitim-pozisyon matrisi, belge türü kataloğu.
- Tarih biçimi gg.aa.yyyy ve kullanıcı saat dilimi; "Ad okunamıyor" kontrolü; İK panosu sayaçları filtreli açılır.

## Sınırlar
Yazılım hiçbir belgeyi idare adına geçerli saymaz; "Uygun" tavsiye olarak kalır; doğrulama insan kararıdır; katalog aday içeriği dört göz yayını olmadan etkin olmaz. Test ve CI sonuçları her paketin faz raporunda ayrı yazılır.
