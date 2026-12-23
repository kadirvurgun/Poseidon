# PRODUCT-UX-DESIGN-06 — Ortak form düzeni ve PR #76 bağımsız QA bulgularının düzeltmesi (20.12.2026)

Kaynak: ürün sahibinin UAT geri bildirimi (düzenleme formları geniş ekranda tek sütun, Kaydet/Vazgeç yerleri farklı) ve 1e246ce4 için bağımsız QA raporu (ACCEPT WITH NOTES, M1–M3, L1–L6). Dal: `feature/product-ux-20261211`.

## Teslim edilen davranış
- **Ortak form düzeni** (`components/patterns/form-layout.css`, `RecordForm`, `RecordFormSection`, `RecordFormActions`, `RecordFacts`, `EnterpriseField size/rowStart`, `EnterpriseFactField`, `useLeaveGuard`, `useFormAttempt`, `form-rules.tsx`): 390 px'te bir, 768/1024 px'te iki, 1440 px'te üç sütun; alan genişliği içeriğe göre; Vazgeç ve Kaydet her formda aynı yerde, uzun formda altta sabit; hata özeti ve alan hataları; kaydedilmemiş değişiklikte sayfa içi soru. Görüntüleme sayfaları aynı sütun düzeninde.
- Düzene taşınan formlar: havuzlama, iş emri, arıza, sertifika ve yenileme, sefer ve vardiya devri, değişiklik yönetimi; personel ve İK formları; filo, şirket/gemi, kullanıcı daveti ve yönetim formları; duruş, teknik, servis raporu, emniyet olayı, risk, iş izni ve diğer teknik/emniyet formları; operasyon, römorkör, yük, siber ve uyum formları. Ayrıntılı liste ajan raporlarındadır; diğer oturuma ayrılmış ekranlar dışarıda kaldı.
- Dokunulmamış form Kaydet'i kapatmaz ve hata göstermez; basınca özet ve alan hataları çıkar, hiçbir şey gönderilmez. Yarım yazılmış tarih/saat gönderimi durdurur (sessizce düşmez).
- Kaydedilmiş sürüm üzerinde çalışan adımlar (gönder, onayla, serbest bırak, kapat) sayfada kaydedilmemiş değişiklik varken çalışmaz; gerekçe düğmenin yanında yazar. İş izninde askıya alma, iptal, kapatma ve teslim, römorkajda durdurma ve römorkör talebinin iptali bilerek bekletilmez; talep iptalinde kaydedilmemiş plan değişikliklerinin kaydedilmeyeceği yazar. Römorkajda "Tamamla" kaydedilmemiş olay varken, römorkör işinin kapanış talebi ve kararı kaydedilmemiş plan varken bekler (kapanış kayıtlı planı belgeler).
- Duruş başlangıç/bitişi tarih-saat girişiyle; saklı değer tam gösterilemiyorsa kişi değiştirene kadar aynen korunur.
- Kullanıcı davetinde kimlik sağlayıcı alanları ve eski merkezi kimlik metni kaldırıldı (istek gövdesi aynı); geliştirici kaynak numaraları görünür metinden çıkarıldı.
- **QA düzeltmeleri:** M1 parametresi olan gemi silinemez, adı "VesselId" ile bitmeyen gemi sütunları model testiyle karara bağlanır; M2 yakıt defteri ve liman çizelgesi hesap dışı iptal sayısını gösterir; M3 bakım listesi vadesi gelenleri önce seçer, tarama sınırı aşılırsa `DueSelectionLimited` (2000 plan: 2.459–4.063 ms / 2.036 sorgu → 849–1.207 ms / 639 sorgu); siber geri yükleme listesi her sistemin en yeni testini önce alır; L1 emniyet notları yeniden görünür; L2 römorkör günlüğü ve havuzlama gridinde gemi sınırı mesajı; L3 vardiya devri `cancelled` alanı; L4 iade edilmiş vardiya devri iptal edilemez; L5 CSV'de negatif sayı sayı kalır.

## Doğrulama (20.12.2026, yerel)
- Sunucu: Release derleme 0 uyarı; Domain 2866/2866, Persistence 360/360, API (entegrasyon dışı) 853/853.
- PostgreSQL, dar kapsam (ajan): 19/19 ve 24/24 (vardiya devri, sefer, yakıt ve liman defteri, geri yükleme testleri, erteleme); vardiya iptali ve gemi silme 409 testleri dahil.
- Ön yüz: tsc ve eslint temiz; vitest tam paket 5453/5453 (381 dosya); API sözleşmesi yeniden üretildi, fark yok.
- Mocked Playwright (ajanlar): form düzeni, emniyet ve ekran specleri 134 geçti, 42 mobil genişlik atlaması; 98/98 kabuk ve grid specleri.
- DEFERRED: tam PostgreSQL entegrasyon paketi (CI), imzalı lab `register-specs`, yardım resimlerinin yeniden çekimi.
- Bağımsız QA (7597e04a): ACCEPT WITH NOTES. M1 (römorkör talebi iptali bekliyordu) ve L1 (tarih alanı Temizle ile boşaltılınca form takılı kalıyordu), L2 (risk değerlendirmesinde şablonla sessiz kaydetme) düzeltildi; L3 (siber geri yükleme sıralamasının uzun geçmişte sorgu maliyeti) açık. Bu belge kanonik sprint veya sürüm kapısı kabulü değildir.

## Açık konular
- Aynı "kaydedilmemiş değişiklik" kuralı henüz uygulanmayan adımlar: değişiklik yönetimi incelemeleri, SOF kesinleştirme, yük gönderme, veri aktarımı commit'i, ControlEvidence ve diğer listelenen ekranlar (sonraki paket).
- PilotGate, PilotProgram, Uat, HrTalent, ParameterPanels ve üç CrewCompliance karar formu ortak eylem çubuğuna taşınmadı.
- 14 dilde metinlerin yaklaşık %10'u İngilizce (eski eksik); yeni çeviriler ana dil incelemesi bekler.
- Kayıtlı rapor tasarımında silinmiş geminin kimliği filtre olarak kalabilir.
- Yardım resimleri eski tasarımı gösterir; lab çekimi gerekir.
- CI ilk koşu (7597e04a) `workspace.spec.ts:30` eski "Name *" etiketi yüzünden kırmızı; 7687b367'de "Name (required)" ile düzeltildi, push 50674193326 ve pull_request 50674199435 yeşil (tam PostgreSQL dahil).
- Bağımsız QA yeniden kontrolü (7597e04a..7687b367): ACCEPT WITH NOTES; M1, L1, L2 düzeltilmiş, gerileme yok; vitest 12 dosya 158/158, tsc temiz, 17 katalog eşit. Notlar: L1/L2 regresyon testi yok; `register-specs/navigation-role-lens-cases.ts` ve `search-cases.ts` hâlâ "Name *" arıyor (CI'de koşmuyor, DEFERRED).
- PR #78 `59f6818f` ile `integration/po-uat2-20261207`'ye birleşti; UAT `uat-20261216-7687b36` (deploy ok 20.12.2026 21:43 UTC, /app 200).
