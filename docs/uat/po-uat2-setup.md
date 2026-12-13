# PO UAT 2. tur — sonraki test turu için hazırlık (07.12.2026)

Bu sayfa, 07.12.2026 uçtan uca test raporundaki kritik engellerden sonra **sizin** (PO) yapmanız gereken adımları sıralar. Şirket kuralları şirketin kararıdır; sistem bunları onaylı olarak yüklemez. Her kuralı bir kişi taslak olarak girer, **başka** bir kişi onaylar (dört göz). İki test hesabınız (`esra` ve `esra.onay`) bu iş için yeterlidir.

Bütün kayıtlar KURGUSAL (gerçek olmayan) test verisidir.

## 0. Deploy ile kendiliğinden gelenler (sizin işiniz yok)

| Ne | Durum |
|---|---|
| DEMO-OP şirketi | **Etkin.** Ticaret unvanı `KURGUSAL Synthetic Operator A Denizcilik A.S.`, ülke TR, İK saat dilimi Europe/Istanbul, temel dil tr-TR, geçerlilik 01.01.2020. Önceden sizin girdiğiniz bir değer varsa o korunur. |
| Ekipman | DEMO-SHIP: ana makine (+ turboşarj), 2 dizel jeneratör, acil jeneratör, dümen makinesi, filika (+ maça), acil yangın pompası, yakıt tankı. DEMO-TUG: iki ana makine, iki azimut iticisi, çekme vinci, çekme kancası (+ acil bırakma), jeneratör, FiFi pompası, can salı. Kritiklik **boş** (değerlendirilmemiş): kritik ekipman tanımı şirket kararıdır. |
| Çekme donanımı (römorkör) | DEMO-TUG için vinç, çekme kancası, çekme halatı, acil bırakma, FiFi kayıtları; durumları "Bilinmiyor". Römorkaj planındaki halat listesi bunları gösterir. |
| Kişiler ve mürettebat | DEMO-SHIP: Kaptan, Birinci Zabit, Başmühendis, İkinci Mühendis, Usta Gemici. DEMO-TUG: Römorkör Kaptanı, Römorkör Makinisti, Gemici. Hepsi **taslak**: kişi doğrulanmamış, istihdam taslak (DEMO-OP), gemi görevi planlı, mürettebat ataması taslak (01.12.2026'dan). Kişi adları yüklenmedi (adlar şifreli saklanır, yalnız ekrandan girilebilir; UAT4 sonrası KURGUSAL kimlik politikası ve anahtarla açıktır). |
| Sefer | DEMO-SHIP için taslak sefer `KURGUSAL-SFR-001` (Mersin → İstanbul, 15.12.2026 planlı). |
| Liman listesi | Türkiye limanları **taslağı**: TRIST İstanbul, TRMER Mersin, TRIZM İzmir, TRIZT İzmit, TRALI Aliağa. Onay sizde (adım 2.7). |
| Dosya ve virüs tarayıcısı | Kurulu. Kanıt dosyası (PNG, JPEG, PDF; en çok 5 MB) eklenebilir. Sunucu yeni açıldıysa tarayıcı imzaları birkaç dakikada yüklenir; bu sürede yükleme reddedilirse biraz sonra tekrar deneyin. |
| Bildirim ekranı | "Bildirim politikası kullanılamıyor" yerine KURGUSAL bakım planı bildirim kuralları yüklüdür (bkz. bölüm 4). |

## 1. Genel kural: taslak → başka kişinin onayı

- Şirket kuralları sayfası: **Ayarlar › Parametreler ve tanımlar › Parametreler ve sistem tanımları › Şirket kuralları** sekmesi (adres `/app/tenant-configuration/rules`). Kısa yol: **Ayarlar merkezi › Parametreler ve tanımlar › Şirket kuralları**.
- Parametreler sayfasının "İstek tamamlanamadı" hatası ayrı bir düzeltmeyle gelir. Bu düzeltme yayına girmeden bu adımlar yapılamaz.
- Her kural türü için sayfada bir bölüm vardır. Onaylı sürüm yoksa "Onaylı sürüm yok" yazar.
- Sistem her tür için **KURGUSAL örnek bir taslak** yükledi. İki yol var:
  - **Örneği kullanmak:** taslağı açın, gerekiyorsa düzeltin, kaydedin. Taslağa yazan kişi onaylayamaz; onayı diğer hesap verir.
  - **Kendi metninizi girmek:** "Yeni sürüm gir" düğmesiyle girip "Taslağı kaydet" deyin.
- Onay düğmesi **"Şirket kuralı olarak onayla"**. "Gerekçe" alanı zorunludur (en az 10 karakter). Örnek: "UAT 2. tur için test kuralı".
- Eksik taslak onaylanmaz; sistem eksik maddeleri listeler.
- Kim ne yapar:
  - Taslağı `esra` (hazırlayan) yazsın.
  - Onayı `esra.onay` versin.
  - Sistemin yüklediği örneği hiç değiştirmeden onaylamak isterseniz, iki hesaptan biri onaylayabilir.

## 2. Tanımlanacak kurallar (bu sırayla)

### 2.1 Risk yöntemi (3×3 matris) — Şirket kuralları sekmesinde DEĞİL
- **Yer:** Emniyet › İş izni ve risk › **Risk şablon kütüphanesi** (`/app/risk-template-library`). Sayfanın altında "Risk yöntemleri (matris)" bölümü vardır.
- **Taslak (`esra`):** "Yeni yöntem" düğmesine basın ve şu alanları doldurun:
  - **Yöntem kodu:** `RM-3X3`
  - **Başlık:** "KURGUSAL 3×3 risk matrisi"
  - **Olasılık kodları** (satır başına bir):
    ```
    L1 Düşük
    L2 Orta
    L3 Yüksek
    ```
  - **Şiddet kodları:** aynı biçimde `S1 Hafif`, `S2 Ciddi`, `S3 Çok ciddi`.
  - **Matris hücreleri:** tam 9 satır, biçim `O Ş SONUÇ SIRA`:
    ```
    L1 S1 LOW 1
    L1 S2 LOW 1
    L1 S3 MEDIUM 2
    L2 S1 LOW 1
    L2 S2 MEDIUM 2
    L2 S3 HIGH 3
    L3 S1 MEDIUM 2
    L3 S2 HIGH 3
    L3 S3 HIGH 3
    ```
  - **SMS / gereksinim kaynakları:** en az bir satır. Örnek: "KURGUSAL SMS bölüm 7".
  - **Değişiklik gerekçesi:** en az 10 karakter.
  - Sonra "Taslağı kaydet".
- **Onay (`esra.onay`):** "Yöntemi yayımla" düğmesine basın ve gerekçe yazın (en az 10 karakter).
- **Sonuç:** risk değerlendirmesinde olasılık ve şiddet seçenekleri gelir.
- **Önceki turdan kalan taslak:** `TEST-CLAUDE-RM-3X3` açılmıyordu. Yeni bir kodla girin (örneğin `RM-3X3`) ya da aynı kodla yeni sürüm oluşturun. Mevcut taslak düzenlenemez; aynı kodla yeni kayıt, sürüm numarasını bir artırır.

### 2.2 MOC etki yöntemi
- **Yer:** Şirket kuralları sekmesi, "Değişikliğin etki değerlendirmesi yöntemi" bölümü.
- **Onay şartları:**
  - Başlık ve Dayanak dolu olmalı.
  - Şu 8 alanın her biri için en az bir soru olmalı: İzinler, Operasyonlar, Emniyet bariyerleri, İzolasyonlar, İnsanlar, Ekipman, Eğitim, Kurallar ve sertifikalar.
  - Her sorunun metni, alanı ve "Zorunlu/İsteğe bağlı" seçimi dolu olmalı.
  - En az bir soru zorunlu olmalı.
- Sistem örneği bu şartları karşılar.
- **Sonuç:** MOC kaydı (Emniyet › Değişiklik ve öneri › Değişiklik yönetimi) incelemeye gönderilebilir.

### 2.3 İş izni türleri ve gaz eşikleri
- **İş izni iş türleri:** "Kayıt ekle" ile her tür için kod ve ad girin. Örnek taslakta 5 tür var: sıcak iş, kapalı alan, yüksekte çalışma, elektrik, kaldırma.
- **İş izni gaz eşikleri:** aşağıdaki 6 değerin her biri tam bir kez girilmelidir (ondalık sayı):

  | Değer | Kural |
  |---|---|
  | O₂ alt sınır (%) | Üst sınırdan küçük olmalı |
  | O₂ üst sınır (%) | |
  | LEL üst sınır (% LEL) | |
  | H₂S üst sınır (ppm) | |
  | CO üst sınır (ppm) | |
  | Gaz ölçümü tekrar aralığı (dakika) | 1–1440 arasında tam sayı |

  Örnekteki sayılar yalnız test içindir; uzman eşiği değildir.
- **Sonuç:** İş izinleri ekranında (Emniyet › İş izni ve risk › İş izinleri) iş türü listesi dolar ve gaz ölçümleri sınıflanır.
- **Not:** Raporda bildirilen döngü ayrı bir ekran işidir: tehlike adımı gönderimden sonra açılıyor, gönderim ise tehlike istiyor.

### 2.4 Emniyet şiddet politikası — şu an TANIMLANAMAZ
- Üründe bu politika için ne bir kural türü ne de bir ekran var. Olay ekranındaki ve kalkış hazırlığındaki "SeverityPolicyUnconfigured" uyarısı bu yüzden sabit görünür.
- Şiddet, olayın ön değerlendirmesinde kişi tarafından seçilir.
- Bu bir **ürün eksiği** olarak kaydedildi. Siber olaylar için ayrı bir "Siber şiddet ölçeği" kuralı var; o yalnız siber kayıtlar içindir.

### 2.5 Gizli bildirim metinleri
- **Yer:** Şirket kuralları sekmesi, "Gizli bildirim metinleri" bölümü.
- **Onay şartı:** "Metin ekle" ile iki alanın her biri için en az bir metin olmalı: "Gizlilik bildirimi" ve "Bildirim prosedürü".
- **Sonuç:** Gizli bildirim ekranı (Emniyet › Emniyet kayıtları › Gizli bildirim) onaylı metinleri gösterir.

### 2.6 Römorkör işini kapatma kuralı
- **Yer:** Şirket kuralları sekmesi, "Römorkör işini kapatma kuralı" bölümü.
- **Onay şartları:** her sorunun metni, "Zorunlu/İsteğe bağlı" seçimi ve "Uygulanmaz yanıtına izin verilir" seçimi dolu olmalı. En az bir soru zorunlu olmalı.
- **Sonuç:** Römorkör işi (Operasyon › Römorkör işleri › İş panosu) kapatma isteğine geçebilir.

### 2.7 Liman listesi (ve isterseniz tedarikçi listesi)
- **Yer:** Şirket kuralları sekmesi, "Liman listesi" bölümü.
- Sistem Türkiye limanlarından oluşan bir taslak yükledi. Kodları kontrol edin, gerekirse ekleyin ve onaylayın.
- Kodlar büyük harf, rakam, `-` veya `_` içerebilir. Bir adı düzeltirken kodu değiştirmeyin.
- **Sonuç:**
  - Seferde liman uğrağı eklenebilir.
  - Öğle raporunda sefer ve liman uğrağı seçilebilir.
  - Yakıt kaydında teslim limanı seçilebilir.
- Tedarikçi listesi de aynı biçimde onaylanırsa yakıt ve yedek parça kayıtlarında tedarikçi seçilebilir.

## 3. Personel akışını açmak (DEMO-OP artık etkin)

Ekranlar önceki turda kullandığınız İK ekranlarıdır. Hazırlayan kişi onaylayamaz; sistemin yüklediği kayıtları iki hesaptan biri onaylayabilir.

1. **Kişileri doğrulayın:** Kişi kaydında "Doğrula" düğmesini kullanın; gerekçe yazın.
   - Sistem 8 KURGUSAL gemi adamı yükledi (DEMO-SHIP'te 5, DEMO-TUG'da 3). Hepsi "Gemi adamı" türünde.
   - İsterseniz önce kişi formundan ad girin. Ad alanı görünmüyorsa bu bir yetki ya da ayar eksiğidir; raporlayın.
2. **Sözleşme türü:**
   - Önceki turdaki `TEST-CLAUDE-SZT` taslağını ya da sistemin `SYN-CONTRACT` taslağını onaylayın.
   - Önceden "Şirket sürenin tamamında etkin değil" hatası veriyordu. Şirket artık etkin olduğu için bu engel kalkmalı.
3. **İstihdam kayıtları:** Kişi doğrulandıktan sonra DEMO-OP üzerindeki istihdam taslaklarını etkinleştirin.
   - Sistemin yüklediği kayıtların sicil numaraları `KRG-DEMO-SHIP-01…05` ve `KRG-DEMO-TUG-01…03`.
   - Önceki turdaki `TEST-CLAUDE-SCL-01` kaydını da bu adımda yeniden deneyin.
4. **Gemi görevi:** İstihdam etkinleşince planlı gemi görevlerini (01.12.2026–01.04.2027) onaylayın.
5. **Mürettebat ataması:** DEMO-SHIP ve DEMO-TUG mürettebat listelerinde atamalar taslaktır.
   - UAT4 (07.12.2026) sonrası deploy'dan itibaren mürettebat politikaları UAT'de **KURGUSAL ayar** olarak tanımlıdır (sürümler `UAT-FICTIONAL-…`). Atama durumu listesinde `Taslak`, `Onboard` (gemide) ve `Planned` (planlı) görünür; `Onboard` seçilen atama, tarih aralığı içindeyse güverte/makine günlüğündeki vardiya zabiti/mühendisi seçicisinde görünür.
   - Pozisyonlar sistemin yüklediği KURGUSAL rütbelerdir (Kaptan, Birinci Zabit, Başmühendis, İkinci Mühendis, Usta Gemici; römorkörde Kaptan, Başmühendis, Usta Gemici).
   - Kişi adı ve sicil no artık kişi formundan girilebilir; şifreli saklanır. Uyruk, dil ve gemi tipi deneyimi KURGUSAL kısa listelerden seçilir.
   - Bu değerler şirket kararı değildir: durum adları, pozisyon kataloğu, kişisel veri işleme amacı ve anahtar saklama gerçek ortamda şirket/hukuk/BT güvenliği kararıdır. Ayrıntı: `docs/operations/uat-deployment.md`, "Mürettebat politikaları (KURGUSAL)".

## 4. Bildirimler (T38) — ne yüklü, ne yok

- **Yer:** Bildirim ekranı. Bildirim kuralları ürün ayarıdır (`Notifications:Rules`); şirket kuralları sekmesinde değildir.
- Sunucu her deploy'da ayarı `manage.py render` ile yazar.
- **Yüklü kurallar:** her KURGUSAL gemi ve römorkör için iki kural (DEMO-SHIP ve DEMO-TUG dahil):
  - `uat-maintenance-due`: bakım planının vadesi geldiğinde, Uyarı düzeyinde.
  - `uat-maintenance-review`: bakım planı inceleme gerektirdiğinde, Bilgi düzeyinde.
  - İkisi de zorunlu değildir ve yükseltme (eskalasyon) içermez.
  - Kaynak etiketi "KURGUSAL UAT bildirim kuralı; şirket kararı değildir"; sürüm `UAT-NOTIFY-v1`.
- **Alıcı:** ilgili bakım planının sorumlu rolü. Planda sorumlu rol yoksa bildirim oluşmaz. Bildirimi görmek için bakım planına bir sorumlu rol atayın.
- **Kanal:** yalnız uygulama içi (e-posta yok; UAT'de SMTP kurulu değil).
- **Hazırlayana giden bildirimler (UAT4-NOTIFY, 07.12.2026'dan itibaren):** üst çubuktaki **zil** simgesi kişinin kendi bildirim kutusudur.
  - Onay bekleyen bir kayıt başka biri tarafından iade edilince, onaylanınca veya reddedilince kaydı hazırlayanlara "Kaydınız iade edildi / onaylandı / reddedildi" bildirimi gelir. Kapsam: risk değerlendirmesi, risk şablonu ve yöntemi, iş izni, MOC, emniyet olayı (yalnız adı açık bildiren kişiye iade), olay incelemesi, kod listesi ve ek alan tanımları, iş akışı tanımları, entegrasyon tanımları, İK izin, sözleşme, yerleştirme, ayrılış, transfer ve vardiya çizelgesi kararları.
  - Size atanan bir onay görevi de zile "Görev atandı" olarak düşer.
  - Bildirimde gerekçe metni, kişi adı ve kayıt içeriği yoktur; yalnız kayıt türü, durum ve kayda giden bağlantı vardır. Bildirimi açmak onu okundu yapar; okundu bilgisi onay değildir.
  - Kaydı hazırlayan kişi kendi kaydını geri çektiğinde veya yeniden gönderdiğinde kimseye bildirim gitmez. Gizli bildirimde bildiren kişiye bildirim gitmez.
- **Kısa notlar (UAT4 sonrası deploy):**
  - **SIMOPS değerlendirme kaydı:** çakışan iş izinleri için ayrı bir SIMOPS değerlendirmesi hazırlanır ve ayrı bir hak (`hse.simops.review.*`) ile onaylanır, iade edilir veya reddedilir. Değerlendirmeyi yazan veya çakışan işlerde görevli kişi karar veremez. Kayıt ve geçmişi iş izni onay ekranındadır.
  - **Olay şiddeti politikası:** emniyet olayı şiddetinin (DÜŞÜK…KRİTİK) hangi sonucu doğurduğu (engellemez / inceleme gerekir / engeller) artık kiracı tanımıdır (kod listeleri ekranı, tür "Şiddet politikası"). Dört göz ile yayımlanmadan şiddet "değerlendirilmedi" kalır; sistem varsayılan değer koymaz.
  - **Mürettebat politikaları:** UAT'de KURGUSAL ayar olarak tanımlıdır (bkz. bölüm 3, adım 5).
- **Merkezi işlem geçmişi (UAT5):** iş izni ve SIMOPS değerlendirmesi, risk, emniyet olayı, MOC, iş emri, römorkör hazırlık kararı, fikir, kayıtlı rapor, kiracı tanımları ve İK kayıtlarının değişiklikleri İşlem geçmişi sekmesinde (Ayarlar › Sistem durumu) görünür. Her satırı yalnız o modülün kaydını okuyabilen kişi görür; emniyet olayını bildiren ve anonim fikir gönderen kişi gösterilmez.

## 5. Üçüncü test kullanıcısı (T40 — olay incelemesinin onayı)

- **Kural:** sunucu, olay incelemesini **ne bildiren ne de incelemeyi yazan** bir kişinin onaylamasını şart koşar.
- **Sorun:** iki hesapla bu adım yapılamaz. Örnek: `esra` bildirdi, `esra.onay` incelemeyi yazdı; onaylayacak kimse kalmaz.
- **Çözüm:** üçüncü bir onay hesabı açılır. Hesabı sunucu yöneticisi açar; ekrandan açılmaz.
- **Komut:** sunucuda, `deploy` kullanıcısıyla, `/opt/poseidon-uat` içinde:

  ```bash
  python3 manage.py add-user esra.inceleme --profile onay --first-name Esra --last-name Inceleme
  ```

  Kullanıcı adı ve ad/soyad örnektir; isteğinize göre değiştirin.
- **Ne olur:**
  - Komut, tek kullanımlık geçici parolayı yalnız yöneticinin ekranına yazar. Kullanıcı ilk girişte parolasını değiştirir.
  - Parolayı bu belgeye veya bir sohbete yazmayın.
- **`onay` profili:** inceleme ve onay yetkilerini (`hse.safety_event.review` dahil) ve KURGUSAL gemi görevlerini içerir.
- **Var olan bir hesabın profilini değiştirmek:** 13.12.2026'dan beri bütün insan hesapları (onay hesapları dahil: `esra`, `kadir`, `esra.onay`) veritabanındadır: rol, yetki, şirket, askıya alma, parola sıfırlama ve e-posta **Ayarlar › Organizasyon › Şirketler ve kullanıcılar** ekranından değişir; bu hesaplarda `set-profile` "managed_on_screen" ile reddedilir. Onay hesaplarının KURGUSAL gemi görevleri ekrandan verilmez; sunucu bunları ayrı bir görev kaydında tutar. Ekranda bir onay hesabının rol paketini değiştirdiyseniz sunucu yöneticisi `python3 manage.py adopt-users` komutunu bir kez çalıştırır; görevler yeni rolle eşleşir.

## 5a. Kullanıcıların ekrana taşınması (IDENTITY-ADOPT, 13.12.2026)

- **İstek:** "admin kullanıcısı esra, kadir, esra.onay… hiçbiri gözükmüyor; normal ekrandan tüm kullanıcı, rol, yetki, şirketleri yöneteyim."
- **Neden görünmüyorlardı:** bu hesaplar sunucudaki operatör yapılandırmasındaydı (`Authentication:Oidc:Memberships`); ekran yalnız veritabanındaki üyelikleri listeler ve yapılandırmadan gelenleri düzenlemez.
- **Ne yapılır (sunucuda bir kez, `deploy` kullanıcısıyla):** `python3 manage.py adopt-users` (yeni sürümün deploy'undan sonra; `migrate-local` de bunu çalıştırır).
- **Sonuç:**
  - `esra`, `kadir`, `esra.onay` ve diğer bütün insan hesapları veritabanına devredilir: aynı hesap kimliği, aynı yetkiler, aynı şirket. Bundan sonra ekrandan yönetilir.
  - `esra` ve `kadir` (`admin-onay`) ekranda **Sistem yöneticisi** rol paketiyle görünür; yetkileri değişmez.
  - Onay hesaplarının KURGUSAL gemi görevleri (kaptan, römorkör kaptanı vb.) yetki değildir: sunucuda ayrı bir görev kaydında kalır. Görevler yalnız hesap etkinken kullanılır; hesap askıya alınırsa görevle karar verilemez.
  - Herkes bir kez yeniden giriş yapar (eski oturumlar kapanır); parola değişmez.
  - Kişi kaydına bağlı olmayan hesap, yetkili yöneticiye giriş e-postasıyla gösterilir.
- **T40 akışı:**
  1. `esra` bildirir.
  2. `esra.onay` incelemeyi yazıp onaya gönderir.
  3. Üçüncü hesap onaylar ya da iade eder.

## 6. Sonra yeniden test edilecek adımlar

Raporda **KALDI** ve **KISMEN** olan adımları aynı iki hesapla yeniden test edin:
- T01–T03 (risk, MOC)
- T06 (iş izni)
- T13 (iş emri kanıtı ve kapanışı)
- T14 (servis raporunda ekipman seçimi)
- T16 (römorkaj planında römorkör ve halat seçimi)
- T17–T18 ve T29 (izin, istihdam, sözleşme türü)
- T22 (günlük incelemesi; mürettebat ataması notuna bakın)
- T38 (bildirim)
- T40 (olay incelemesinin onayı, üçüncü hesapla; bkz. bölüm 5)
