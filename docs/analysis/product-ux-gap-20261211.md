# POSEIDON ürünleşme eksiklik analizi — menü, grid ve tanımlama ekranları (11.12.2026)

Talep: kullanıcı 11.12.2026 — "uygulamayı profesyonel satacak hale getir". Örnek şikâyet: sentetik gemiler seed ediliyor ama ürünü satın alan müşteri (UAT `esra`) kendi gemisini nereden tanımlayacağını göremiyor. Menüde eski girişler sayfalara/sekmelere taşınınca yapı karıştı. Menüye tıklayınca grid yerine doğrudan detay/pano açılıyor.

İncelenen kod: `feature/local-identity-20261209` @ 3c9d22b1 (Keycloak'ın kaldırıldığı en güncel dal; bu analizin dalı `feature/product-ux-20261211` ondan açıldı).

## 1. Bulgular

### 1.1 Tanımlama (ana veri) ekranları dağınık ve eksik
| Varlık | Backend | Ekran | Sorun |
|---|---|---|---|
| Gemi / römorkör | Oluştur/güncelle var (`DirectoryCommands.cs:28-29`); silme/pasife alma yok | Filo › Filo genel bakış içinde "Oluştur" (`ProductApp.tsx:126,283`), editör `DirectoryEditor.tsx:144-148` | Ayarlar/Tanımlamalar altında **yok** (`SettingsNav.tsx:23-39`, `menu-v2.ts:109`). Form 4 alan: kod, ad, tür, şirket. IMO/bayrak/tip/klas/tonaj ayrı "regulatory profile" ekranında. `GrossTonnage`, `BollardPullTonnes` için yazma API'si yok (`Entities.cs:45-59`). Durum alanı yok (`Entities.cs:34-43`), tür sonradan değiştirilemez. Düğme yalnız `directory.write` + kiracı geneli yönetim yetkisiyle çıkıyor |
| Gemi tipi / klas | Katalog yok (`VesselTypeReader.cs:3-4`) | — | Serbest metin |
| Filo grupları | Varlık yok | — | — |
| Şirket | Oluştur/güncelle (`DirectoryCommands.cs:26-27`) | `CompanyGrid` | Pasife alma İK ekranında, ayrı yerde |
| Departman, pozisyon, kişi | CRUD var | Personel sekmeleri içinde | Tanımlama değil, işlem menüsünün altında |
| Limanlar, tedarikçiler, sertifika tipleri, iş izni tipleri, kontrol listeleri | Tipli tablo yok; `CompanyRule` liste türleri (`CompanyRulePolicy.cs:32-48`) | `/app/tenant-configuration/rules` | "Şirket kuralı" adı altında gizli; ana veri olarak bulunamıyor; tedarikçi ERP alanları eksik (`TechnicalSupplyScreens.tsx:51-66`) |
| Ekipman hiyerarşisi | Oluştur/güncelle; silme yok | Teknik › Ekipman | Kayıt **hep Taslak** kalıyor (`CK_Asset_Draft`, `TechnicalStorage.cs:137`); ekipman tipi kataloğu yok |
| Yedek parça | Gemi bazlı (`CriticalSpareEndpoints.cs:60-63`) | Salt-okuma kataloğu | Kiracı düzeyi parça kataloğu yok |
| Eğitim/kurs tipleri, risk şablonları, entegrasyon, iş akışı, parametre, kod listeleri, kullanıcı/rol | CRUD var | Çeşitli | Çalışıyor ama dağınık menü yerlerinde |
| Bildirim kuralları | Kiracı düzeyi kural CRUD'u yok (`NotificationEndpoints.cs:110-116`) | Yalnız kişisel tercih | — |
| Dinamik alanlar | Yalnız MOC kayıtlarında (`TenantDefinitionPolicy.cs:38-39`) | — | Diğer kayıt tiplerine açılmalı |

### 1.2 Menüye tıklayınca grid gelmiyor
59 menü sayfasının açılış görünümü (`menu-v2.ts`, `App.tsx:114-212`):
- **~35 sayfa** önce çıplak gemi listesi/seçici gösteriyor, kayıtlar ancak gemi seçilince geliyor (ör. `TechnicalScreensWorkspace.tsx:73-74`, `SafetyScreensWorkspace.tsx:68-69`, `CrewPlanningWorkspace.tsx:84-85`, `RiskAssessmentWorkspace.tsx:117,135`, `CertificateWorkspace.tsx:322-323`, `CommandDashboardWorkspace.tsx:186-187`). Tüm gemileri gemi sütunu + filtreyle listeleyen tek sayfa İş izinleri (`PermitToWorkWorkspace.tsx:188-206`).
- **17 sayfa** salt-okuma panoya açılıyor (`CommandDashboardWorkspace`, ~50 rota anahtarı; KPI kutuları + bölüm panelleri, kayıt eylemi yok).
- **8 sayfa** doğrudan tek kaydın iş akışını/formunu açıyor (tug-prep, towage, tug-log, drydock, emergency, competence, fitness, watch-rest; ör. `TowageWorkspace.tsx:144-146`).
- Gerçek ve gemi seçmeden açılan CRUD grid: yalnız **4** sayfa (iş izinleri, şirketler-kullanıcılar, sistem tanımları, iş akışı).
- Hiçbir listede araç çubuğunda **Sil/Pasife al** yok; satır çift tıklama 0 dosyada.

### 1.3 "Sekmeler" aslında ayrı ekranlar
`MenuPageBar` (`EnterpriseSidebarNav.tsx:207-229`) her sekmeyi başka `/app/<key>` rotasına bağlantı olarak çiziyor. Her sekme kendi çerçevesi, kendi gemi seçimi ve durumu olan ayrı bir çalışma alanını yeniden yüklüyor. Bir sayfada 9 sekmeye kadar var (vessel-workspace). Sayfanın `page` görünümü yoksa rastgele ilk sekme açılış oluyor (`menu-v2.ts:349-350,406`). Eski menü girişlerinin sekmeye dönüşmesi karmaşanın kaynağı.

### 1.4 Ortak grid bileşeni yetersiz
- `DataTable` (`components/patterns/DataTable.tsx`): yalnız çerçeve. Sütun modeli, sıralama, sütun filtresi, sayfalama, seçim, dışa aktarma ve Yeni/Düzenle/Sil/Görüntüle araç çubuğu yok.
- `DefinitionGrid`: arama + yan panel var; sıralama, sayfalama, dışa aktarma ve çoklu seçim yok.
- 63 dosya hâlâ elle yazılmış `<table>`, 38 dosya ayrı önceki/sonraki sayfalama kullanıyor. CSV yalnız 7 ekranda.

### 1.5 Bilgi mimarisinde tanımlama/işlem ayrımı yok
Ayarlar bölümü "Organizasyon / Sistem / Proje" gruplarından oluşuyor. Müşterinin satın alma sonrası kurulum sırası (şirket → filo grubu → gemi → departman/pozisyon → personel → ekipman → katalog/kod listeleri → kurallar → kullanıcılar) hiçbir yerde rehberlenmiyor.

## 2. Hedef yapı

### 2.1 Menü: dört ana alan
1. **İşlemler** — Bugün, Filo, Operasyon, Römorkör, Emniyet, Teknik, Personel, Uyum. Her sayfa önce **grid** açar.
2. **Raporlar** — rapor listesi grid'i, panolar, göstergeler, filo analizleri. Panolar yalnız burada ve "Genel bakış" sayfalarında kalır.
3. **Tanımlamalar** (müşterinin kendi ana verisi):
   - Organizasyon: Şirketler, Filo grupları, **Gemiler ve römorkörler**, Departmanlar, Pozisyonlar
   - Teknik: Gemi tipleri, Ekipman tipleri, Yedek parça kataloğu, Tedarikçiler
   - Emniyet ve uyum: Sertifika tipleri, Eğitim/kurs tipleri, İş izni tipleri, Risk şablonları, Kontrol listeleri, Limanlar
   - Kod listeleri ve dinamik alanlar
4. **Altyapı** — Parametreler, Entegrasyonlar, İş akışı ve onaylar, Bildirim kuralları, Kullanıcılar ve yetkiler, Marka, Sistem durumu, Proje/pilot. Kurulum sihirbazı ("İlk kurulum": adım adım, eksik tanımları gösterir).

### 2.2 Standart sayfa kalıbı (her işlem ve tanım sayfası)
- `/app/<key>` → **Liste**: `EntityGrid` — sunucu taraflı sayfalama, sütun başlığından sıralama, sütun filtreleri, genel arama, varsayılan "Tüm gemiler" + gemi sütunu/filtresi (gemi seçici zorunlu değil), kayıtlı görünümler, CSV/Excel dışa aktarma, çoklu seçim.
- Araç çubuğu: **Yeni · Görüntüle · Düzenle · Sil / Pasife al · Dışa aktar**. Satır çift tıklama = Görüntüle. Yetkisi olmayan eylem gizli değil, gerekçeyle pasif.
- `/app/<key>/new`, `/app/<key>/<id>` (görüntüle), `/app/<key>/<id>/edit`. Kayıt içi sekmeler kaydın kendi bölümleri (genel, ekler, geçmiş, onaylar). Menü sekmesi olarak başka ekran açılmaz. "Listeye dön" filtreleri URL'den korur.
- **Silme kuralı**: başka kayıtça kullanılmayan taslak gerçekten silinir. Kullanılmış ana veri ve gönderilmiş/onaylanmış operasyon kaydı silinmez; pasife alınır veya iptal edilir. Denizcilik kayıtları saklama yükümlülüğü ve denetim izi bunu gerektirir. Her işlem denetlenmiş SaveChanges yolundan geçer.
- Pano/özet görünümü gerekiyorsa sayfanın "Özet" sekmesi olur, açılış olmaz.

## 3. İş paketleri (öncelik sırası)

| ID | Paket | Kapsam | Kabul özeti |
|---|---|---|---|
| UX-01 | EntityGrid temel bileşeni | Sütun modeli, sıralama, sütun filtresi, sunucu sayfalama, seçim, araç çubuğu, çift tıklama, CSV dışa aktarma, URL durumu, boş/yükleniyor/hata/çevrimdışı durumları, 17 dil etiketleri | Bileşen testleri; klavye ve `aria-sort` erişilebilirliği |
| UX-02 | Liste/Detay sayfa kabuğu ve rota kuralı | `ListPage`, `RecordPage` (görüntüle/düzenle/yeni), `/app/<key>/<id>[/edit]`, listeye dönüşte filtre koruma, ortak liste sorgu sözleşmesi (`?q=&sort=&page=&pageSize=&vessel=`) | Rota testleri |
| MD-01 | **Gemiler ve römorkörler tanımı** | `Vessel.Status` (Aktif/Pasif) + genişletilmiş tanım: IMO (kontrol basamağı), MMSI, çağrı işareti, bayrak, gemi tipi, klas, GT/NT/DWT, inşa yılı, bağlama limanı, filo grubu, römorkör çekme gücü; pasife alma; gemi kimlik geçmişi (ad/bayrak/sahip/işletmeci, RAD-006). Tanımlamalar › Gemiler grid + form; migration + seed + testler | `esra` ile yeni gemi tanımlanır, listede görünür, pasife alınır |
| MD-02 | Filo grupları ve gemi tipi kataloğu | Tipli tablolar + grid/form | — |
| UX-03 | Menü yeniden yapılandırma | İşlemler/Raporlar/Tanımlamalar/Altyapı; sekme→kayıt içi bölüm veya ayrı liste; `page` görünümü olmayan sayfa kalmaz; Ayarlar hub'ı yeni yapıya | `menu-v2` testleri: her rota anahtarı tek yerde |
| MD-03 | Tipli ana veriler | Limanlar, tedarikçiler, sertifika tipleri, iş izni tipleri, ekipman tipleri, eğitim tipleri. Kural listelerinden tipli tablolara geçiş; mevcut onaylı kural listeleri seed/geçiş ile taşınır | Kullanılan kayıt silinemez, pasife alınır |
| MD-04 | Ekipman yaşam döngüsü ve parça kataloğu | Taslak→Aktif→Pasif; kiracı düzeyi parça kataloğu | — |
| OP-01…06 | İşlem sayfalarını grid-first'e çevirme | Modül dalgaları: Emniyet, Teknik, Personel, Uyum, Römorkör, Operasyon. Her sayfa tüm gemiler grid'i + Yeni/Görüntüle/Düzenle/Sil; panolar "Özet" sekmesine | Sayfa başına grid testleri |
| RPT-01 | Raporlar alanı | Rapor listesi grid'i, panolar, dışa aktarma | — |
| SET-01 | İlk kurulum sihirbazı ve UAT yetkileri | Eksik tanım kontrol listesi; `esra` profiline `directory.write` + kiracı yönetimi | `esra` gemi/şirket/personel tanımlayabilir |
| RAD-* | PO aday geliştirmeleri | `docs/requirements/po-rad-20261210.md` (RAD-001/002/004/015 önce) | — |

## 4. Kısıtlar
- Kimlik/oturum kodu kullanıcının diğer oturumunda (`feature/local-identity-20261209`, PR #72) değişiyor. Bu dal oraya dokunmaz; o dal ilerledikçe bu dala birleştirilir.
- Sunucu yetki projeksiyonu değişmez: menü yeniden düzeni yalnız sunum. Gizlemek yetki vermez veya kaldırmaz.
- Emniyet kararları, imzalar ve doğrulanmış kanıt seed edilmez. Silme/pasife alma işlemleri denetim izine yazılır.
- Test kadansı: paket sonunda hedefli testler gerçekten koşulur. Tam suite ve CI bundle kapısındadır. Docker yanıtsızsa PG testleri DEFERRED.
