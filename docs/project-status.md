# POSEIDON — PR16 ve yerelleştirme durumu

## UAT-QA-OPEN-20261230 — 28.12 UAT denetiminin açık kalan 10 maddesi; yerel doğrulandı, PR/CI bekliyor (30.12.2026)
- Yeni formda gemi alanı (48 ekran), gemisiz filo özeti (34 ekran), alan bazlı retler, çekincelerin tek Hakkında notuna taşınması, rozet sayıları, tek Geri bağlantısı, rol başına tek ana sayfa, sertifika/fatura dosyaları (migration `UatRecordFiles`), işlem geçmişinde kişi filtresi + sunucu sıralaması, yetki matrisi taşması. Yerel: build 0 uyarı, Domain 3529, Persistence 415, API unit 1028, Python 861, vitest 6167/6167, tsc/eslint 0. PG entegrasyon CI'da. Ayrıntı: `docs/phases/UAT-QA-OPEN-20261230.md`.

## UAT-QA-20261229 — 28.12 UAT QA/UX denetiminin 63 bulgusu; CI yeşil, main'e birleşti, UAT'de, kabul edilmedi (30.12.2026)
- KRİTİK arıza listesi ve olay kanıt dosyası hataları, sayfalar arası gemi bağlamı, Yeni'de gemi kartı, yerinde gemi filtresi, liste durumu, grid sütun/rozet/boş durum, Geist yazı tipi ve tip ölçeği, kullanıcı araması, tarih/saat girişleri, boş kayıt engeli, yönetim ekranları tam sayfa kayıt, römorkör iş no `RMK-YYYY-NNNN` (migration). Yerel: build 0, tsc 0, eslint 0, hedefli birim testleri geçti, vitest 6100/6100 (birleşme sonrası). CI 52616393285 (`f3cb9e80`) 8/8 yeşil (PG + Playwright dahil); PR #94 → main `62e2f130`, UAT deploy 52641417960 başarılı. Bağımsız backend QA bulguları düzeltildi. Açık kalanlar faz raporunda. Ayrıntı: `docs/phases/UAT-QA-20261229.md`.

## SEC-HARDENING-20261225 — Tüm kodun güvenlik incelemesi ve sertleştirme; yerel doğrulandı, CI bekliyor, kabul edilmedi (25.12.2026)
- main üzerinde 9 alanlı inceleme: SQLi/XSS/path traversal/tenant sızıntısı yok; bir SSRF (harici kimlik arka kanalı) ve ~30 orta/düşük yetki, görevler ayrılığı, dosya, oturum ve altyapı bulgusu düzeltildi (en az yetkili DB rolü, şifreli yedek, CSP, Actions SHA). Yerel: build 0, Domain 3500/3500, Persistence 409/409, API birim 67/67, tsc/eslint 0, hedefli vitest 43/43. PG testleri CI'da. İlk UAT deploy öncesi operatör eylemi gerekir (age anahtarı). Ayrıntı: `docs/phases/SEC-HARDENING-20261225.md`.

## REST-BACKEND-20261224 — Tüm bildirim aileleri için şirket yükseltme kuralları; kaptanın dinlenme kaydı imza yetkisi (NP-04); yerel alt paket (24.12.2026)
- Sertifika (gemi/personel), tatbikat, eğitim ve geçici MoC bildirimleri yürürlükteki şirket kurallarıyla olay başına bir kez, yalnız kaydı okuyabilen hedefe yükseltilir; hedef yoksa görünür "NO_RECIPIENT"; "yalnız tanım" notu kaldırıldı (17 dil). Atanmış kaptan gemideki bir kişiye süreli, gerekçeli, geri alınabilir "Kaptan adına imza" yetkisi verir (MLC A2.3.12); kendine veremez (domain + DB); imza temsilciyi ve veren atamayı saklar; PDF/CSV "Kaptan adına: <görev>". Yerel: domain 27/27, API PG 8/8 + regresyon 17/17, MigrationRollback 9/9, python 46/46, tsc/eslint 0, vitest 113/113. Bağımsız QA PASS, iki orta bulgu düzeltildi. Kabul değildir. Ayrıntı: `docs/phases/REST-BACKEND-20261224.md`.
## REST-FRONTEND-20261224 — çevrimdışı kabukta yalnız seçili dil + kılavuz kaynağı (24.12.2026)
- Çevrimdışı önbellek TR/EN kabuğu (11,36 MiB) ve yalnız kişinin seçtiği dili tutar; kabuk bütçesi 40 → 32 MiB geri alındı. Önbellekte olmayan dil çevrimdışıyken İngilizce + görünür not; çevrimiçi olunca yeniden denenir. integration-hub rehberi (TR/EN) entegrasyon profili ve ERP şablonlarını anlatacak şekilde güncellendi. PDF kılavuz yeniden üretimi DEFERRED (help-screenshots iş akışında workflow_dispatch yok, yalnız `screenshots/**` push). Yerel: tsc 0, eslint 0, hedefli vitest geçti, build 0, Playwright offline spec 2/2, manual.test 14/14. Bağımsız QA ACCEPT_WITH_FIXES, düzeltildi. Dal `feature/rest-frontend-20261224`, PR yok. Kabul değildir. Ayrıntı: `docs/phases/REST-FRONTEND-20261224.md`.

## I18N-REST-20261224 — 14 dilde kalan İngilizce arayüz metinleri; yerel alt paket (24.12.2026)
- Bileşen kopyaları, menü/sayfa etiketleri (`pairs.m_*`) ve hata kodu mesajları (`problem.codes.*`) dahil EN ile aynı kalan ~2.600 benzersiz metin/dil 14 dile çevrildi; dört katalog için EN-kopyası koruma testi + yorumlu izin listesi. Yerel: python 6/6, vitest 6004/6004, tsc 0, build 0 (32,84/40 MiB). Bağımsız QA 13 PASS + ar 1 major, tüm bulgular düzeltildi. Kabul değildir. Ayrıntı: `docs/phases/I18N-REST-20261224.md`.

## UAT-BUNDLE-20261224 — integration wave 2 (23.12.2026)
- `integration/uat-20261224`: PO6 A–D, UI align, UXF-10, NP-04/08/10/15, VDR phases 2–3 and the crew 40P01 fix merged into one bundle; conflicts resolved keeping both sides, OpenAPI exported again. Local: build 0, Domain 3442/3442, EF model clean, tsc/eslint 0, vitest green after fixes (timeouts only). Independent QA ACCEPT_WITH_FIXES, fixes applied. Integration package, not accepted. Details: `docs/phases/UAT-BUNDLE-20261224.md`.

## PO6-C — Ham kodlar, İngilizce metin ve yanıltıcı durumlar (PO UAT 23.12.2026); yerel doğrulandı, kabul edilmedi
- Ortak kod→etiket katmanı (`codeWord`), 126 kod etiketi 17 dilde ve 13 backend dosyasının kod literallerini denetleyen test. Örnek kural metinleri, mevzuat planı konuları ve rol UAT senaryoları 17 dilde (yalnız bilinen kaynak metne eşleşince). Filo matrisinde "Veri yok" artık yeşil değil; başlık/menü uyumu; düzen düzeltmeleri (iş numarası, denetim kimliği ve sıralama, kural detayı, araç çubuğu, "Miktar ekle"). Yerel: tsc 0, eslint 0, hedefli vitest geçti. CI 51369273762 (13a10624) 7/7 yeşil. Bağımsız QA: ACCEPT WITH NOTES; MINOR bulgular düzeltildi. Tarayıcı ölçümü DEFERRED. Dal `fix/po6-c-language-20261223`. Ayrıntı: `docs/phases/PO6-C-20261223.md`.

## PO6-A — PO UAT denetimi engelleyicileri; yerel alt paket (23.12.2026)
- Dal `fix/po6-a-blockers-20261223` (PR yok). Seed kayıtlarının sistem hesabı (boş GUID) yüzünden açılmayan sefer, vardiya devri, risk şablonları, ödül, bağlantı/eşleme detayları; olay Görüntüle salt-okuma; boş arıza 422 ve gemi başına benzersiz arıza numarası (migration `DefectNumberKey`); varış Yeni listesi; pozisyon ve kaynak/gereksinim Düzenle; asistanın komuta merkezi iş kuyruklarını görmesi, ham kodların sözcüğe çevrilmesi, "Genel bilgi" etiketi ve panel katmanı. Olay detayındaki "Hizmet kullanılamıyor" yeniden üretilemedi. Bağımsız QA (0 blocker, 2 major düzeltildi); CI run 51395141491 (`6ecbfbcd`) YEŞİL. Bu, UAT'a dağıtım veya sürüm kabulü değildir. Ayrıntı: `docs/phases/PO6-A-20261223.md`.

## UAT-BUNDLE-20261223 — Birleşik paket UAT'ta: `uat-20261223-82e2228` (23.12.2026)
- PR #83 birleşmesi `82e2228c` (#82, #77, #79 dahil) sunucuda derlenip elle deploy yoluyla yüklendi; 07:42:54Z `deploy ok`, yeni migration'lar uygulandı. Sağlık: api healthy, `/app` 200, `/api/v1/companies` ve 14 yeni rota oturumsuz 401, API günlüğünde hata yok. Copilot modeli `claude-sonnet-5-6`, API açıldı. Render: karar yetkileri yalnız admin-onay/onay'da, 8 pilot/uzman yetkisi hiçbir profilde yok. Dağıtımdır, sürüm kabulü değildir. Ayrıntı: `docs/phases/UAT-BUNDLE-20261223.md`.
## FINAL-CLEANUP-20261223 — Bildirim yükseltme kuralları motora bağlandı, yardım başlığı, eski kod kataloğu çevirileri; yerel alt paket (23.12.2026)
- Motor yürürlükteki bakım ailesi kurallarını okur: işletmeci yolu olmayan Açık bildirim bekleme süresi dolunca kuraldaki role/kişiye bir kez yükseltilir (denetimli, kiracıya kapalı); kullanılamayan hedef görünür "TargetUnavailable" olarak kaydedilir. "Mobil görevlerim" yardım başlığı menüyle aynı (17 dil). Eski kod kataloğunda EN kalan 98 anahtar 14 dile çevrildi + koruma testi. Bağımsız QA ACCEPT_WITH_FIXES, bulgular düzeltildi. Ayrıntı: `docs/phases/FINAL-CLEANUP-20261223.md`.

## UXF-10 — İş akışı panel formları, kalan gridler, nozzle form deseni, rol emekliye ayırma, bildirim yükseltme kuralları; yerel alt paket (23.12.2026)
- Sertifika/gemi/mürettebat/römorkör panel formları RecordFormActions + useFormAttempt; CrewSelfService, RiskStarters, ConfidentialReporting ortak grid (CSV yok); nozzle formları CheckedForm; TenantRoleRetire ve bildirim yükseltme kuralı tanımları (motor okumaz). Bağımsız QA ACCEPT_WITH_FIXES, 7 minor düzeltildi. Ayrıntı: `docs/phases/UXF-10.md`.

## NP-08 + NP-15 — ERP eşleme şablonları, salt okunur API anahtarı, AIS konumu ve harita; yerel doğrulandı, CI bekliyor, kabul edilmedi (23.12.2026)
- Dal `feature/np-08-15-20261223` (PR yok). SAP/BC/Logo şablonları NOT_VERIFIED; API anahtarı yalnız hash, bir kez gösterim, kapsam/süre/iptal/hız sınırı/denetim; yalnız `/api/v1/public/` GET, `NATIVE-API-KEY-READ-1` profili ve güvenlik kapısı kuralı. AIS sağlayıcı yoksa NOT_CONFIGURED, dış karo varsayılan kapalı. Yerel: Domain 3383/3383, Persistence 389/389, API birim hedefli 29/29, PG hedefli 5/5, profil kaydı 5/5, tsc 0, ilgili vitest 26/26. Bağımsız QA ACCEPT WITH NOTES; notlar düzeltildi. Ayrıntı: `docs/phases/NP-08.md`, `docs/phases/NP-15.md`.

## VDR-PHASE23-20261223 — VDR faz 2 (salt okunur otomatik alım) ve faz 3 (YZ taslak özeti); yerel doğrulandı, kabul edilmedi (23.12.2026)
- Kullanıcı onayı 23.12.2026, uzman doğrulaması bekliyor. Şirket ayarı iki kişi kuralıyla açılır (varsayılan kapalı). Otomatik alım: özet kontrolü, ClamAV, aynı paket bir kez, "otomatik alındı, incelenmedi" ve insan kararı. YZ özeti: yalnız türetilmiş zaman çizelgesi, atıflı, etiketli, kesik yanıt EKSİK, ifade metni ve ses gönderilmez, içeriksiz denetim.
- Yerel: build 0, domain 15/15, API PG 4/4 + denetim/sözleşme 16/16, tsc 0, VDR vitest 13/13. Ayrıntı ve CI/QA: `docs/phases/VDR-PHASE23-20261223.md`.

## UXF-09 — Kalan ekranlarda grid ve düğme düzeni; yerel alt paket, bağımsız QA bulguları düzeltildi (23.12.2026)
- 19 ekran/ekran grubu ortak EntityGrid ve RecordFormActions düzenine geçti (çakışma merkezi, rol UAT, pilot kapısı, veri güven merkezi, içe aktarma geçmişi, çevrimdışı politika, kullanıcı yönetimi sunucu grid'i (CSV yok; QA kararı), kod listeleri, entegrasyon teslimatları, rapor sonuçları, İK eğitim açıkları, eğitim tipleri, şirket listeleri, şirketler, kimlik yönetimi sekmeleri, platform yönetimi, marka). Yerel: tsc 0, eslint 0, vitest 5575/5575. QA düzeltmeleri: kullanıcı listesi ve rapor sonucu tarayıcı CSV'si kaldırıldı, çakışma CSV'sinden kişi adı çıkarıldı, editableGroupsHint 14 dile çevrildi. Ayrıntı: `docs/phases/UXF-09-GRID-FINISH.md`.


## STCW-PERSON-CREDENTIALS-02 — Belge türü kataloğu (Ayarlar), dört göz yayını; yerel doğrulandı, CI bekliyor, kabul edilmedi (21.12.2026)
- Katalog: kod, grup, STCW referansı, geçerlilik, süresiz, endorsement, uyarı kademeleri, yerine geçme. Yazan yayımlayamaz. 30 aday STCW türü taslak olarak yüklenebilir. Kişi belgesinde tür katalogdan seçilir; yayımlanmamış tür gönderilemez.
- Yerel: yeni domain sınıfı 14/14, API 853/853, Persistence 360/360, model kayması yok, sözleşme 46/46, tsc 0. PostgreSQL DEFERRED → CI. Matris/pozisyon bağlantısı açık. Ayrıntı: `docs/phases/STCW-PERSON-CREDENTIALS-02.md`.

## STCW-PERSON-CREDENTIALS-01 — Personel belgeleri kişiye bağlı (PO UAT, 19.12.2026); yerel doğrulandı, CI bekliyor, kabul edilmedi (21.12.2026)
- Kişi kartında belge yönetimi (taslak/gönder/doğrula/yenile, taranmış kopya, beyan eden doğrulayamaz); gemi mürettebat kartı yalnız okur. Uygunluk, sicil, OCIMF ve çevrimdışı kopya kişiden okur; eski gemi kartı şablonu kişiye taslak yazar. Yeni PO analizleri kaynak sistemine eklendi.
- Yerel: Domain 2892/2892, API 853/853, Persistence 360/360 (Integration hariç), tsc 0, ilgili vitest geçti. PostgreSQL DEFERRED → CI; bağımsız QA bekliyor. STCW-02..05 açık. Ayrıntı: `docs/phases/STCW-PERSON-CREDENTIALS-01.md`.

## VDR-PHASE1-20261221 — Köprüüstü seyir veri kaydedicisi (VDR) faz 1; CI yeşil ve bağımsız QA ACCEPT (22.12.2026)
- PO talebi (test-po/5, PS-VDR-AN-01): cihaz profili ve yıllık test, olay sonrası koruma görevi (görev ayrılığı), paket özeti/karantina, türetilmiş zaman çizelgesi, inceleme ve DPA panosu; `/app/vdr`, 17 dil. Faz 2/3 kapalı; ham paket ve ses POSEIDON'a gelmez.
- Yerel sonuçlar: Domain 2877/2877, API birim 853/853, Persistence 360/360; hedefli vitest 1028/1028; tsc ve lint temiz.
- İlk CI (50689153394) kırmızıydı:
  - PG senaryoları 500 döndü, çünkü VDR işlemleri denetimin kapalı listesinde (`RiskOperations`) yoktu.
  - Yardım sayfası ve 409 cümleleri eksikti.
  - Hepsi düzeltildi ve bir koruma testi eklendi.
- Bağımsız QA ilk turda REJECT verdi; bulgular düzeltildi. Son durum: CI 50785591723 (3d929984) 6/6 yeşil, bağımsız QA ACCEPT. PR #79'un tabanı 23.12.2026'da `integration/po-uat2-20261207` yapıldı ve dal bu tabanla birleştirildi; yeni CI bekliyor. Ayrıntı: `docs/phases/VDR-PHASE1-20261221.md`.

## NP-04 + NP-10 — Aylık dinlenme saatleri kaydı ve raporlama (zamanlanmış çalıştırma, e-posta, grafik); dal push edildi, PR açılmadı, kabul edilmedi (23.12.2026)
- Dal `feature/np-04-10-20261223` (taban `integration/po-uat2-20261207` 82e2228c). NP-04: 31x48 yarım saat ızgarası, onaylı kurala göre gün denetimi (önceki haftanın doğrulanmış saatleriyle), denizci/kaptan imzası (audit, yalnız ekleme, imzadan sonra düzenleme yeni revizyon), MLC A2.3.14 istisnası (ikinci kişi), ihlal listesi, denetimli CSV/PDF. NP-10: STD-04/06/07/08/09/10 etkin (STD-03 kaynak kaydı olmadığı için kapalı), sunucu zamanlayıcısı, sahibin doğrulanmış adresine SMTP e-postası, grafik.
- Yerel: Domain 3389/3389; Api hedefli PG testleri (NP-04 yolculuk testi, NP-10/CONFIG-REPORTS/SCREENS-REPORTS, S1/endpoint profile) geçti; EF bekleyen değişiklik yok; tsc/eslint temiz; ilgili vitest geçti. Bağımsız QA: NP-04 RET → bulgular düzeltildi; NP-10 KABUL (orta bulgular düzeltildi). CI sonucu ve açık maddeler: `docs/phases/NP-04.md`, `docs/phases/NP-10.md`.
- Devam 23.12.2026 (aynı dal): NP-04 kaptan imzası yalnız gemide geçerli Master ataması olan kişiden (atama imzayla saklanır, audit'te görünür, atama bitince imza geçerli kalır, yeni imza reddedilir); NP-10 geçersiz sahipte zamanlama nedeniyle PAUSED, art arda hatada üstel bekleme ve N hatada (şirket kuralı REPORT_SCHEDULE_RULE, varsayılan 5) duraklatma, sahip/config.approve yeniden başlatır; STD-07 katalog adı, STD-06/09 satır sınırı dönem filtresinden sonra. Hedefli PG/Domain/vitest testleri geçti; önceki CI (32ba665a) run 51339935087 başarılı.

## PRODUCT-UX-DESIGN-07 — Karar formları ortak düzende, "önce taslağı kaydedin" kalan ekranlarda; PR #80 birleştirildi `4d09e3d8`, QA ACCEPT WITH NOTES, UAT `uat-20261216-cf0458f` (21.12.2026)
- Pilot, UAT, İK, parametre ve mürettebat uyum karar formları ortak düzende; MOC, SOF, içe aktarma ve kontrol kanıtında kaydedilmiş sürüm adımları kaydedilmemiş değişiklikte bekler; DESIGN-06 QA notları L1–L3 kapandı. Ayrıntı: `docs/phases/PRODUCT-UX-DESIGN-07.md`. Açık sorun (önceden var): `VoyageRecordsPanel.test.tsx:209` geri dönüş yarışı.

## PRODUCT-UX-DESIGN-06 — Ortak form düzeni; birleşti, UAT'ta (21.12.2026)
- PR #78 (7687b367) CI iki koşuda yeşil, bağımsız QA 7597e04a ve 7687b367 için notlu kabul (ACCEPT WITH NOTES); `59f6818f` ile birleşti, UAT `uat-20261216-7687b36`. Açık notlar: L3 siber sorgu maliyeti, imzalı lab `register-specs` içinde eski "Name *" etiketi (DEFERRED), L1/L2 için regresyon testi eksik. Ayrıntı: `docs/phases/PRODUCT-UX-DESIGN-06.md`.

## NP-07 — Mobil uygulama: kurulabilir PWA, kamera kanıtı, onay kutusu, web push (VAPID); yerel paket, push edilmedi, kabul edilmedi (21.12.2026)
- Dal `feature/np-mobile-20261221`. Yerel: build 0/0, Domain 2995/2995, Persistence 379/379, API 856/856 (Integration dışı), tsc 0, eslint 0, ilgili vitest geçti. PostgreSQL testleri (WebPushApiTests, S1ScopeCoverage), gerçek cihaz push/kamera ve bağımsız QA DEFERRED. VAPID anahtarı yoksa NOT_CONFIGURED. Ayrıntı: `docs/phases/NP-07.md`.

## NP-14 — Bordro ve ekip masrafları (MLC 2006 Std A2.2); yerel paket, push edilmedi, kabul edilmedi (21.12.2026)
- Dal `feature/np-payroll-20261221`. Yerel: build 0/0, Domain 2990/2990, Persistence 385/385, API 853/853 (Integration dışı), tsc 0, vitest 14 dosya 1203/1203. Bağımsız QA RED'in 8 bulgusu düzeltildi (30/360 gün kuralı, içinde bulunulan ay, iki gemide tek aile ödemesi, geri çekmede RELEASE, talebe özel fiş dosyası, aile ödemesi kişi kuralı, bilinmeyen gün null, parmak izi ScaleId); QA yeniden kontrolü bekliyor. Vergi/SGK hesabı yok; yasal bordro defteri değildir. PostgreSQL testleri ve bağımsız QA DEFERRED. Ayrıntı: `docs/phases/NP-14.md`.

## NP-13 — Bütçe, fatura, üçlü eşleştirme, ödeme kaydı, tedarikçi portalı; yerel paket, push edilmedi, kabul edilmedi (21.12.2026)
- Dal `feature/np-finance-20261220`. Yerel: build 0/0, Domain 2922/2922, Persistence 373/373, API 850/850 (Integration dışı), tsc 0, ilgili vitest geçti. PostgreSQL testleri ve bağımsız QA DEFERRED. Yasal defter değildir. Ayrıntı: `docs/phases/NP-13.md`.

## NP-01/02 — Kalkış ve römorkör kararlarının eksik kaynakları; yerel paket, push edilmedi, kabul edilmedi (15.12.2026)
- Acil durum ve gerekli sertifika kontrolleri gerçek kayıtları okur; römorkaj hava durumu kaydı, iki kişilik şirket sınırları ve ekranı eklendi. Olgular tamamsa Kaptan RELEASE, atanmış Tug Master GO verebilir; eksik olguda sunucu reddeder. Yetki kuralları değişmedi. Emniyet QA 1 (`a2e06c31`) ret verdi; bulgular düzeltildi (hava için ikinci kişi ve güncel gözlem, gemiden ayrılan görevli, onaylı dinlenme kuralı, donanımda olmayan ekipman). Sonra üç karar eklendi: dinlenmenin 24 saatini sayma yöntemi şirket kuralının zorunlu kalemi oldu, kalkış sağlık gereği tanımsızsa bilinmiyor kalır, yanlış kanıt taslağını yazarı geri çekebilir. Emniyet QA 2 (`02ce6291`) de ret verdi; düzeltildi: tek kişi kötü hava kaydını, arıza kritikliğini veya talim bulgusunu kaldıramaz, başka işe yazılmış kötü hava atlanmaz, dinlenme sayılan en kısa süre şirket kuralının zorunlu kalemidir.
- Emniyet QA 3 (`a6059bf5`) de ret verdi: tek kişi ölçütü gevşeterek kararı açabiliyordu. Artık tek kural var: tek kişinin gevşettiği değişiklik ikinci kişi onaylayana kadar sayılmaz. Hedefli yerel testler geçti. Tam paketler, Playwright, yeniden bağımsız QA ve CI yapılmadı. Emniyet QA 4 ve QA 5 de ret verdi; QA 5 düzeltmeleri (iki yönlü kişi karşılaştırması, yedek parça, REGULATORY_FACT ekranı) yerelde doğrulandı, PostgreSQL testleri CI'de. Ayrıntı: `docs/phases/NP-01.md`, `docs/phases/NP-02.md`.


## PRODUCT-UX-DESIGN-02..05 — Tek grid yapısı, sade menü, gerekçeli iptal; DESIGN-04 UAT'ta, DESIGN-05 CI bekliyor (16.12.2026)
- DESIGN-04: PR #75 CI yeşil (7f3b2722), integration'a birleşti, UAT `uat-20261216-7f3b272`. DESIGN-05 yerelde; PostgreSQL testleri CI'ye DEFERRED, bağımsız QA yapılmadı. Ayrıntı: `docs/phases/PRODUCT-UX-DESIGN-02-05.md`.

## IDENTITY-LOCAL-01 — Yerleşik kimlik yönetimi, Keycloak kaldırıldı; CI yeşil, birleşti, UAT'ta; bağımsız QA bekliyor (14.12.2026)
- 14.12.2026: PR #72 CI yeşil (16c5b1fd), integration'a birleşti (96b57f75); UAT `uat-20261214-96b57f7` (PR #73 deploy düzeltmeleri ile). Kullanıcılar taşındı, sistem yöneticisi `admin` açıldı. Giriş öncesi açık kimlik adresleri PO onayıyla güvenlik kapısına kaydedildi; pilot öncesi insan güvenlik incelemesi gerekir. Ayrıntı: `docs/phases/IDENTITY-LOCAL-01.md`.
- Kullanıcı kararı (09.12.2026): Keycloak yok. Şifre/MFA (uygulama + e-posta + kurtarma kodu), kilitleme, sıfırlama, e-posta doğrulama, oturumlar, Google/Microsoft/OIDC/LDAP, profil (dil, resim), ünvan, kullanıcı grupları + rol/yetki bağlantıları, kimlik politikası (yazan ≠ onaylayan), login-as (salt okunur), kiracılık modu (SaaS/on-prem).
- Yerel kapı: Release derleme; Domain 2448/2448, Persistence 310/310, API 752/752; UAT betikleri 46/46; ön yüz tsc/lint temiz, vitest 4788/4797 (9 hata yerel Node 22 kaynaklı çevrimdışı kabuk testi). CI (PR #72, 3c9d22b1): PostgreSQL 1503/1506 — 3 kırmızı (1'i base'de de kırmızı); gizli bilgi taramaları insan onayı bekliyor. CI durma sınırına ulaşıldı, kullanıcı kararı bekleniyor. Ayrıntı: `docs/phases/IDENTITY-LOCAL-01.md`.
## PRODUCT-UX-19/20 + MD-03 eki — OFF-10 bulguları, RAD-006 gemi kimlik geçmişi, eğitim tipi katalog FK; yerel paket, push edilmedi, kabul edilmedi (13.12.2026)
- İş emri çevrimdışı kuyruğu yenilemeden sonra yeniden açılır; OFF-10 lab hazırlığı yazıldı; IMO temelli beyan edilen kimlik geçmişi (ad/bayrak/malik/işletmeci/MMSI/çağrı işareti, yalnız ekleme, yaptırım taraması yapılandırılmadı); İK planı ve yetkinlik matrisi eğitim tipini katalogdan seçer.
- Yerel: build 0/0, Domain 2774/2774, Persistence 351/351, API 819/819 (Integration dışı), tsc 0, ilgili vitest geçti. PostgreSQL ve lab yolculuğu DEFERRED. Ayrıntı: `docs/phases/PRODUCT-UX-19.md`, `docs/phases/PRODUCT-UX-20.md`, `docs/phases/PRODUCT-UX-09.md`.

## PRODUCT-UX-01/02 — Satılabilir ürün düzeni: tanımlar ve tüm gemiler grid'i; yerel paket, push edilmedi, kabul edilmedi (12.12.2026)
- Tanımlamalar menüsü; EntityGrid; gemiler/römorkörler, filo grupları, gemi tipleri, şirketler, limanlar, tedarikçiler, iş izni iş türleri, zorunlu sertifikalar. İşlem sayfaları (emniyet, teknik, personel) gemi seçtirmeden tüm gemiler grid'iyle açılır.
- Yerel: backend build 0/0, Domain 2476/2476; vitest ilgili paketler geçti (ürün+bileşen 3547/3548, tek hata koşu sırasında düzenlenen dosya). PostgreSQL ve Playwright DEFERRED. Kimlik taban dalı CI kırmızı olduğu için push yok. Ayrıntı: `docs/phases/PRODUCT-UX-01.md`, `docs/phases/PRODUCT-UX-02.md`.

## REWARD-INCENTIVE-20261207 — Ödül, takdir ve teşvik (57.01 Rev3) kendi ekranında; yerel alt paket, kabul edilmedi (07.12.2026)
- `reward-and-incentive` kendi ekranını açar (RewardWorkspace): rubrik ve katalog, program ödül ayarları, bağımsız inceleme, puan defteri, kontrollü ödül, itiraz. 241 rota: AÇILIYOR 217 · ALIAS 24 (PARTIAL 0).
- Kapalı bırakılanlar (YZ, dış gönderim, parasal ödül, ekip aday gösterme, defter düzeltmesi, duyuru, rapor dışa aktarımı) sayfada ve faz raporunda listelenir.
- Dal `feature/reward-incentive-20261207`; PR/merge/deploy yok. Gerçek PostgreSQL entegrasyon testleri DEFERRED. Canonical sayım değişmez. Ayrıntı: `docs/phases/REWARD-INCENTIVE-20261207.md`.

## HR-PARTIAL-SCREENS-20261207 — dört kısmi İK rotası kendi ekranında; yerel alt paket, kabul edilmedi (07.12.2026)
- `position-definitions`, `training-plan`, `crew-qualification-review`, `crew-hr-dashboard` kendi ekranını açar; `employment-history` tam karşılık (kişi kartı). 241 rota: AÇILIYOR 216 · ALIAS 25 (PARTIAL 1: `reward-and-incentive`).
- Dal `feature/hr-partial-screens-20261207`; PR/merge/deploy yok. Gerçek PostgreSQL entegrasyon testleri DEFERRED. Canonical sayım değişmez. Ayrıntı: `docs/phases/HR-PARTIAL-SCREENS-20261207.md`.

## PO-UAT-FIXES-20261205 — PO UAT raporu U-01..U-26, dalga 9/10, yeni arayüz D1–D6; UAT'de yayında, kabul edilmedi (06.12.2026)
- PR #69 → #70 → #71 (taslak). UAT `uat-20261206-3227851`. Canonical sayım değişmez: 114/121 iş, 932/970 SP; pilot/emniyet/mevzuat kapıları açık.
- CI: tek kırmızı adım gizli tarama (dalga 8'den kalan insan pini). Diğer adımlar yeşil. Ayrıntı: `docs/phases/PO-UAT-FIXES-20261205.md`.

## SCREENS-WAVE-6 — kalan 15 ekran; kabul edilmedi (04.12.2026)
- Öneri takibi, takdir, gemi durumu, yük ve tehlikeli madde, iş akışı. 196 ekranın 196'sı rotalı; rota kabul demek değildir. Yerel kapı geçti, QA ve CI bekliyor.
- Canonical sayım değişmez: 114/121 iş, 932/970 SP. Ayrıntı: `docs/phases/SCREENS-WAVE-6-20261204.md`.

## SCREENS-WAVE-3, 4, 5 — kayıt girilen ekranlar; hiçbiri kabul edilmedi (04.12.2026)
- Dalga 3 (değişiklik yönetimi, izin, sefer ve vardiya devri, yönetimin gözden geçirmesi): QA notlarla kabul, ilk CI kırmızı (1290 testin 3'ü), düzeltme `ac5920fd` CI'da. Bir testin nedeni henüz bilinmiyor.
- Dalga 4 (İK sözleşme ve vardiya, siber, karar kuralları): QA notlarla kabul, ilk CI gizli taramada durdu, düzeltme `f5080cb9` CI'da.
- Dalga 5 (14 kalan ekran, entegrasyon): yerel kapı geçti, QA ve CI bekliyor. Canonical sayım değişmez: 114/121 iş, 932/970 SP. Ayrıntı: `docs/phases/SCREENS-WAVE-3/4/5-20261204.md`.

## SCREENS-WAVE-2 — eksik analiz ekranları, ikinci dalga (yalnız okuma); yerel kapı geçti, gönderilmedi, CI bekleniyor (04.12.2026)
- `integration/full-screens-2-20261204` (taban dalga 1). 79 ekran açıldı (65 + emniyet okumaları 14), çoğu kısmi. Yeni yazma ucu, migration ve yetki yok. Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- Bağımsız QA `03507744` ACCEPT, yeşil CI şartıyla; `3c6acab6` ACCEPT-WITH-NOTES, aynı şartla. PostgreSQL testleri, üretim derlemesi ve tarayıcı yolculuğu DEFERRED; UAT'ye dağıtılmadı. Ayrıntı: `docs/phases/SCREENS-WAVE-2-20261204.md`.

## SCREENS-WAVE-1 — eksik analiz ekranları, birinci dalga; yerel kapı geçti, bağımsız QA notlarla kabul, CI bekleniyor (04.12.2026)
- `integration/full-screens-20261203` (taban 12248ef0). 13.05 listesinden 35 ekran kimliği açıldı: parametreler, yönetim panosu ve raporlar, İK, teknik/PMS, komuta panelleri, mürettebat. Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- Docker'sız backend testleri geçti; PostgreSQL testleri DEFERRED (CI). UAT'ye dağıtılmadı. Ayrıntı ve yapılmayanlar: `docs/phases/SCREENS-WAVE-1-20261204.md`.

## UAT-DEPLOY-01 — PO test ortamı (tek VPS, sentetik veri) + issue geri bildirim döngüsü; UAT host'ta çalışıyor, insan girişi ve QA bekleniyor (27.11.2026)
- `feature/uat-deploy-20261127` (main ea52ed3f). Canonical sayım değişmez: 114/121 iş, 932/970 SP; pilot kapılarını kapatmaz.
- Docker imajları (api/migrator/web), Caddy+Keycloak+PostgreSQL compose, VPS kurulum/deploy/yedek betikleri, `main` yeşilse GHCR→SSH deploy workflow'u, `UAT-Fixes: #N` ile deploy sonrası issue yorumu/kapatma, TR geri bildirim şablonları. Varsayılan profiller karar/onay yetkisi vermez. Ayrıntı: `docs/phases/UAT-DEPLOY-01.md`, rehber `docs/operations/uat-deployment.md`.
- Gerçek host (AWS EC2 m7i-flex.large, Ubuntu 26.04): imaj build + deploy PASS (`uat-20261127-274701c`), HTTPS/health/app 200, OIDC yönlendirme 302, Keycloak yönetim konsolu dışarıya 404, yedek+cron PASS. `test_uat_deploy` 10/10. Açık: tarayıcıda insan girişi, CI secret-scan yeniden koşusu (yanlış pozitifler `7a3d15c7` ile düzeltildi), dosya özellikleri (S3+ClamAV), self-hosted runner, bağımsız QA.

## LAB-FOLLOWUPS-20261123 — lab NSS yükleme QA notları; yazıldı, CI ve uçtan uca ekran görüntüsü koşusu bekleniyor (23.11.2026)
- `fix/lab-followups-20261123` (main 494045ee). Yalnız sentetik DEV-OIDC lab aracı; ürün davranışı ve canonical sayım değişmez (114/121 iş, 932/970 SP).
- `lab_profile_ca.py`: Windows'ta da tam set (nss3/mozglue/softokn3/freebl3); Linux'ta `LD_PRELOAD`/`LD_AUDIT` reddi (`nss_preload_refused`) ve NSS_InitReadWrite sonrası `/proc/self/maps` ile her NSS ailesi nesnesinin pinned paketten yüklendiği doğrulaması (`nss_foreign_library`). Ekran görüntüsü ön kontrolü artık traceback yazmaz; Linux no-skip kapısı en az 41 test ister. Ayrıntı: `docs/phases/LAB-FOLLOWUPS-20261123.md`.
- Yerel (Windows): lab profil testleri 41 koşu OK, 4 skip (POSIX-yalnız). Açık: bu commit için Application foundation CI ve help-screenshots uçtan uca koşusu, pull_request CI.

## HELP-MANUAL-DOWNLOAD-01 — CI'da yeniden üretilen 196 görüntü + uygulama içinden TR/EN PDF kılavuz; yazıldı, QA bekleniyor (23.11.2026)
- `feature/manual-download-20261123` (entegrasyon başı 4f7d87ca). Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- Zorunlu olmayan `help-screenshots` iş akışı (Ubuntu, sentetik lab): run 45075963418 başarılı; 196 written + 196/196 match. `/app/help` artık TR/EN PDF indirme bağlantıları sunar; boyut, taslak etiketi ve `reviewed:false` gösterilir. PDF'ler çevrimdışı önbelleğe girmez. Ayrıntı: `docs/phases/HELP-MANUAL-DOWNLOAD-01.md`.
- Açık: bağımsız QA, UG-6 insan onayı, dil seçicide küre simgesinin metinle örtüşmesi (görüntülerde görünür, önceden de vardı).

## ADMIN-POLISH-BUNDLE-20261122 — mobil UI + yardım merkezi + davet e-postası + hız sınırlama entegrasyonu; yerelde doğrulandı, PG/CI bekleniyor (22.11.2026)
- `integration/admin-polish-20261122` (main 36d5d183) ← 7f196f8c, a41fe952, 4ac9a7d6, 34205ea9. Canonical sayım değişmez: 114/121 iş, 932/970 SP (pilot işleri insan kapısı).
- QA: mobil ACCEPT-WITH-NOTES→7f196f8c; yardım merkezi REJECT→a41fe952; davet e-postası güvenlik QA REJECT→a7418de1/4ac9a7d6; hız sınırlama ACCEPT-WITH-NOTES→34205ea9.
- Migration çakışması: rate-limit `20261124110002_RateLimitCounters` olarak yeniden üretildi (Up/Down aynı), bekleyen model değişikliği yok.
- Yerel: Release build 0 uyarı; domain 1673/1673, persistence birim 198/198, API birim 522/522; frontend typecheck/lint 0, vitest 3100/3100 (Node 26); i18n 17 katalog aynı anahtar seti; OpenAPI yeniden üretimi fark yok (501 yol). DEFERRED: PG/API integration (CI), entegrasyon başı bağımsız QA. Ayrıntı: `docs/phases/ADMIN-POLISH-BUNDLE-20261122.md`.

## USER-ADMIN-03 — davet e-postası (outbox) + kiracı davet süresi; yazıldı, PG testleri CI'da (22.11.2026)
- `feature/invite-email-20261122` (main 36d5d183). Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- İsteğe bağlı davet e-postası: aynı denetimli işlemde outbox satırı, şifreli alıcı+token (terminalde silinir), sistem aktörü dağıtıcı, SMTP STARTTLS, 5 deneme/geri çekilme, `NOT_CONFIGURED` dürüst durum; kiracı davet süresi 1–168 sa (varsayılan 24). Ayrıntı: `docs/phases/USER-ADMIN-03.md`.
- Yerel: build 0/0, domain 1673/1673, persistence birim 182/182, API birim 502/502, frontend hedefli 959/959, typecheck/lint 0. DEFERRED: API PG testleri (CI), gerçek SMTP, bağımsız QA.

## INVITE-RATELIMIT-FOLLOWUPS — davet/oturum açma hız sınırı, outbox süpürme kararı, Data Protection anahtar halkası; YAZILDI, PG testleri CI'da (23.11.2026)
- `fix/invite-ratelimit-followups-20261123` (main 494045ee). Canonical sayım değişmez. USER-ADMIN-03 QA N3/N4/L2 ve RATE-LIMIT-01 açık maddesi (davet oluşturma/yeniden gönderme + `/login` sınırı, sözleşme değişikliği).
- N4 anahtarlı adres özeti idempotency parmak izinde; N3 yalnız `InvitationDelivery:Mode=Disabled` süpürür; 429 `request_limit` + Retry-After (OpenAPI + api.d.ts + 17 dil); `DataProtection:KeyDirectory` + üretimde fail-fast. Ayrıntı: `docs/phases/INVITE-RATELIMIT-FOLLOWUPS-20261123.md`. DEFERRED: PG testleri (CI), bağımsız QA.

## RATE-LIMIT-01 — paylaşımlı (PostgreSQL) hız sınırlama; YAZILDI, birim testleri yerelde geçti, PG testleri CI'da (22.11.2026)
- `feature/rate-limit-20261122` (main 36d5d183). Canonical sayım değişmez. USER-ADMIN-02 açık maddesi "process-local limiter" kapatıldı (opt-in `RateLimiting:Store=Postgres`).
- HMAC anahtarlı bölüm özeti (ham kimlik/IP/token saklanmaz), tek ifadeli atomik sayaç, sınırlı arka plan temizliği, mağaza yoksa yerel sınırlayıcıya loglu/metrikli geri dönüş, 429 + Retry-After. Ayrıntı: `docs/phases/RATE-LIMIT-01.md`.
- Bağımsız QA: ACCEPT-WITH-NOTES; M1 (pencere DB saatinden), M2 (S1 IL koruması + tek izinli tip), L1, L4, N1 düzeltildi. Yerel: build 0 uyarı; Persistence 186/186, Domain 1650/1650, API birim 514/514; PG testleri CI'da (fe53e398 yeşil). Açık: davet oluşturma/login sınırı (sözleşme değişikliği), migration numarası entegrasyonda 20261124110002 olarak çözüldü.

## Mobil ekran görüntüleri paketi — 196 görüntü, 13 kılavuz; QA notlarla, kapı CI bekleniyor (22.11.2026)
- `integration/help-mobile-20261122` (main c4915375 + `feature/help-screenshots-mobile-20261122`). Canonical sayım değişmez.
- Masaüstü + mobil (390×844) TR/EN 196 PNG, köken kaydı 196/196; yardım paneli 768 px altında mobil görüntüyü gösterir; el kitabı 49 görüntü. Ayrıntı: `docs/phases/USER-GUIDE-01-UG2.md`.
- Açık UI kusurları (görüntülerde görünür): mobil üst çubuğun arkası, bazı rozet örtüşmeleri, mobil onay kutusu boyutu, TR denetimde "Added".

## Diller + kullanım kılavuzu paketi — resimli el kitabı, 14 dil kılavuz taslağı; #56 ile birleşti (22.11.2026)
- `integration/help-locales-20261122` (taban main f4e44501, kılavuz paketi #55 sonrası). Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- UG-4 TR/EN resimli el kitabı üreticisi (HTML + PDF); UG-5 14 dil × 54 kılavuz makine taslağı ("gözden geçirilmedi" uyarısı, sayfa bazlı EN yedeği); kullanıcı/davet ekranı 14 dile çevrildi. Ayrıntı: `docs/phases/LOCALES-MANUAL-BUNDLE-20261122.md`.
- Yerel: frontend 3075/3075, el kitabı 25/25, build çevrimdışı envanter 36/128. Açık: UG-6 insan onayı, mobil görüntüler.

## Kılavuz paketi — davet/kabul, ekran görüntüleri, 54 sayfa kılavuzu, ürün düzeltmeleri; #55 ile birleşti (22.11.2026)
- `integration/guide-bundle-20261122` (main dde4bb50 + USER-ADMIN-02 + UG-2 + UG-3 + `fix/guide-findings-20261122`). Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- USER-ADMIN-02 davet/kabul; UG-2 ekran görüntüsü hattı (6 kılavuz, 64 PNG); UG-3 54/54 sayfa kılavuzu TR/EN (`reviewed:false`); kılavuz yazarken bulunan 6 ürün hatası düzeltildi (günlük inceleme bağımsızlığı migration'ı dahil). Ayrıntı: `docs/phases/GUIDE-BUNDLE-20261122.md`.
- Yerel: frontend 2316/2316, typecheck/lint 0, günlük inceleme PG 21/21. DEFERRED: mobil görüntüler, UG-4/5/6.

## Yönetim + yardım paketi — kullanıcı/yetki ekranı ve sayfa kılavuzu, #54 ile birleşti (22.11.2026)
- `integration/admin-help-bundle-20261122` (main 4d3b75c4 + USER-ADMIN-01 577e2f57 + UG-1 7246f69d + user-admin kılavuzu). Canonical sayım değişmez: 114/121 iş, 932/970 SP.
- USER-ADMIN-01: üyelikler uygulama içinden (DB) yönetilir; 13.03 rol paketleri; karar yetkileri pakette yok; yetki verenin yetkisini aşamaz; kendi üyeliği ve son yönetici korunur; config kimlikleri config'den yönetilir. Açık: USER-ADMIN-02 (tenant'lar arası kimlik kapma → davet/kabul).
- UG-1: her sayfada `?` / Shift+? yardım paneli (Kılavuz/Neden/AI kapalı), ağ çağrısı yok, çevrimdışı; 4 sayfa TR/EN kılavuz; kapsam koruması. Tüm içerik `reviewed:false` (insan SME onayı UG-REV-01).
- Yerel: API birim 478/478, USER-ADMIN-01 PG entegrasyon 18/18, frontend 2284/2284, typecheck/lint 0. DEFERRED: gerçek IdP giriş yolculuğu, Playwright/axe.

## Polish paketi — saat kaynağı + tema tamamlama, QA notlarla, kapı CI bekleniyor (21.11.2026)
- `integration/polish-bundle-20261121` (main 84d4cd6e + TimeProvider e37ed8c0 + tema 4dadc56f + N1). Canonical sayım değişmez: 114/121 iş, 932/970 SP, %96,08.
- 142 doğrudan saat okuması → enjekte `TimeProvider` + `WallClockGuardTests`; tema token/grafik/radius + `hardcoded-colors` koruması. Ayrıntı: `docs/phases/POLISH-BUNDLE-20261121.md`.
- DEFERRED: yerel PG entegrasyon (Docker yok), gerçek tarayıcı tema kapısı, preset font/ikon.

## Pilot program yazılım kiti — YAZILDI, DOĞRULANMADI, KABUL DEĞİL (21.11.2026)

**Canonical ilerleme değişmedi: 114 iş / 932 SP / 970 SP = %96,08.**

- DEV-076, 077, 078, 079, 095, 096, 121 (38 SP) için pilot kiti `integration/final-bundle-20261121` dalına entegre edildi (`feature/pilot-kit-20261121` `9159e0de`, migration `20261124080000_PilotProgramKit`, [faz raporu](phases/PILOT-KIT-20261121.md)).
- Kit, gerçek pilot ekibine şunları verir: haftalık kontrol listeleri, yapılandırılmış geri bildirim, P0/P1/P2 issue triage, ölçülmüş taban çizgisi ve pilot değer okuması, hafta kapanışı ve CONTINUE/EXPAND/FIX/STOP kararı (bu karar yalnız atanmış Product Owner verir, görev ayrılığıyla).
- Durum **AUTHORED_UNVERIFIED / NOT ACCEPTED**. Bu işler gerçek dünya pilot faaliyetleridir ve yazılım bunları tamamlayamaz. Gerçek pilot koşulup kanıtlanana ve insanlar imzalayana kadar açık kalırlar. Hiçbir pilot sonucu, ölçüm, UAT onayı veya karar iddia edilmiyor ya da seed edilmiyor.
- S1 kapsam farkı +10/+10/+10. Feature CI `44862152432` entegrasyon sırasında hâlâ koşuyordu.
- Final kapı QA notları takibi (`fix/pilot-kit-followup-20261121`, YAZILDI): hafta kapanışı ve program kararında genişletilmiş görev ayrılığı (sunucu + DB tetikleyicisi `20261124090000_PilotProgramDutySeparation`), DEV-077 "completed" maddelerinde sahip modülün tamamlanma durumu zorunlu (denetim izi yalnız insanın yazdığını kanıtlar, tamamlanmayı değil), `job_not_submitted` etiketi 17 dilde, PilotProgramKit Designer yeniden üretildi. Kabul durumu değişmedi.

## S11 kabul edildi — notlarla, YALNIZ YAZILIM KAPSAMI (21.11.2026)

**Canonical ilerleme: 114 iş / 932 SP / 970 SP = %96,08** (önceki: 103 iş / 861 SP, %88,76). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, S5 8/69, S6 9/87, S7 13/121, S8 13/124, S9 10/92, S10 11/99, **S11 11/71** kabul.

- **Kabul kapsamı: yazılım.** Pilot hazır DEĞİL: S11'in insan/operasyon kısımları açık kapı (aşağıda); go/no-go motoru bugün GO üretemez (SECURITY/OFFLINE/DR/TRACE kapıları DEFERRED).
- Hedef: PR #49 head `e0639fa7` → main `c6a7036`. CI push `44856983692` + pull_request `44856990162` yeşil; critical-write kapsama kapısı `PASS_ACTUAL_CURRENT_CRITICAL_SCOPE` 303/303 (278 kritik rota şablonu, 0 geçersiz satır).
- Bağımsız S11 QA: 2 tur (53dd7845 RED, B1 DEV-072 telemetri ürüne bağlı değil; PR CI `44851819969` kırmızı — `NotificationTests.cs:291` tarih bombası; 53dd7845..e0639fa7 yeniden kontrol B1/N1/N2/N5 çözüldü, **ACCEPT**), engelleyici yok — [kanıt](evidence/s11-20261122-e0639fa7/qa/s11-gate-independent-review.md), [faz raporu](phases/S11-GATE-20261122.md).
- Kabul: DEV-069, 070, 071, 072, 073, 074, 075, 093, 094, 117, 118.
- Teslim: pilot veri import şablonları + satır kökeni, mutabakat raporu (UNKNOWN korunur, imza yalnız insan veri sahibi), DR yedek/geri yükleme/prova betikleri, gizlilik güvenli pilot metrikleri (<5 katılımcı bastırılır, gözlem yok → UNKNOWN), gemi/römorkör regülasyon SME inceleme iş akışı, gemi/römorkör rol UAT kayıtları, go/no-go incelemesi (motor GO üretmez; GO/CONDITIONAL_GO yalnız tüm kapılar PASS + P0=0), PMS type approval ve ISO 27001/27701 yol haritası taslakları.
- Açık insan/operasyon kapıları: DEV-070 veri sahibi sign-off; DEV-071 gerçek DR provası + ölçülmüş RPO/RTO + imzalı rollback; DEV-072 saklama süresi/politika referansı (DPO) ve MinContributors=5 onayı; DEV-073/093 SME sign-off; DEV-074/094 UAT eşikleri/koşuları; DEV-075 Product Owner go/no-go (SECURITY/OFFLINE/DR/TRACE DEFERRED → GO imkânsız); DEV-117/118 yol haritası onayları. Hiçbir onay iddia edilmiyor.
- Sıradaki: kalan 7 iş / 38 SP pilot haftası (DEV-076–079, 095, 096, 121) — gerçek pilot gerektirir.

## S10 kabul edildi — notlarla; S6 DEV-101/102 kabul (20.11.2026)

**Canonical ilerleme: 103 iş / 861 SP / 970 SP = %88,76** (önceki: 90 iş / 746 SP, %76,91). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, S5 8/69, **S6 9/87**, S7 13/121, S8 13/124, S9 10/92, **S10 11/99** kabul.

- Hedef: PR #48 head `09fc33d` → main `6bba4f3`. CI push `44802159747` + pull_request `44802178895` yeşil; critical-write kapsama kapısı `PASS_ACTUAL_CURRENT_CRITICAL_SCOPE` 288/288 (263 kritik rota şablonu, 0 geçersiz satır).
- Bağımsız S10 QA: 2 tur (6ea3a2b RED, B1 DEV-092 römorkör offline çatışma çözümünde insan kapısı yok / B2 DEV-113 SIRE import audit before/after kanıtsız; 6ea3a2b..09fc33d yeniden kontrol B1/B2 çözüldü, **ACCEPT**), engelleyici yok — [kanıt](evidence/s10-20261121-09fc33d/qa/s10-gate-independent-review.md), [faz raporu](phases/S10-GATE-20261121.md).
- Kabul: DEV-064, 065, 066, 067, 068, 091, 092, 113, 115, 119, 120; S6 eki DEV-101 (ACCEPT), DEV-102 (ACCEPT-WITH-NOTES; QA `4c41e57`, S10 kapısında regresyon yok).
- Teslim: denetime hazır pilot paketi (her okumada yeniden yetkilendirme, resmî kayıt değil etiketi), veri güveni sinyalleri (READY yok, UNKNOWN → REVIEW_REQUIRED), pilot offline yolculuğu, performans taban çizgisi aracı, pilot öncesi güvenlik kapısı, römorkör operasyon geçmişi + offline akış (çatışma çözümü yalnız insan), SIRE 2.0 import + offline kanıt (ithal eden kabul edemez, bulgu OPEN kalır), v46.3 regresyon paketi (45/11/140), römorkör ve gemi buyer demoları (sentetik, imzasız); SOF finalize + downtime/LoH yaşam döngüsü.
- Notlar: DEV-067 ölçüm gerçek PG'de hiç koşmadı (p95 zarfı yok); DEV-068 kapı `INCOMPLETE` (medium 49, secret-scan eksik); DEV-115 route snapshot yenilenmedi; S6 migration sırasız kimlik (ayrıntı kanıt dosyasında).
- Açık insan/uzman kapıları: kabul edilmiş p95 zarfı, secret-scan istisnaları/pin, OCIMF SIRE lisanslı format, bulgu kapatma iş akışı, tazelik politikası, kalıcı offline binary yakalama, demo verisi sentetik, DEV-068 medium bulguları güvenlik sahibi incelemesi. Hiçbir onay iddia edilmiyor.
- Sıradaki: S11.

## S9 kabul edildi — notlarla (20.11.2026)

**Canonical ilerleme: 90 iş / 746 SP / 970 SP = %76,91** (önceki: 80 iş / 654 SP, %67,42). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, S5 8/69, S6 7/71 (87 SP'nin), S7 13/121, S8 13/124, **S9 10/92** kabul.

- Hedef: PR #47 head `916e158` → main `f1c2d51`. CI push `44766423323` + pull_request `44766440442` yeşil; critical-write kapsama kapısı `PASS_ACTUAL_CURRENT_CRITICAL_SCOPE` 271/271 (251 kritik rota şablonu).
- Bağımsız S9 QA: 2 tur (c678218 RED, B1 ISPS dosya metadata sızıntısı / B2 `{action}` yer tutucu çakışması / B3 römorkaj crew test aktörü; c678218..916e158 yeniden kontrol B1–B3 çözüldü, N2 SOUND, **ACCEPT-WITH-NOTES ×10**), engelleyici yok — [kanıt](evidence/s9-20261120-916e158/qa/s9-gate-independent-review.md), [faz raporu](phases/S9-GATE-20261120.md).
- Kabul: DEV-058, 059, 060, 061, 062, 063, 089, 090, 111, 114.
- Teslim: kalkış hazırlığı birleştirme + Master kalkış kararı (RELEASE yalnız CURRENT + READY); emniyet olayı/ramak kala bildirimi (gizli bildiren), analiz → bariyer/aksiyon → etkinlik (görev ayrılığı, Closed ≠ Effective); sesten olay taslağı + değerlendirme (yalnız NAMED DRAFT hand-off); doküman karşılaştırma + ISPS/RESTRICTED güvenlik kontrolleri; römorkaj yürütme (READY üzerinde GO, yalnız atanmış insan Tug Master), römorkör günlük defteri, drydock–sertifika–survey–iş emri bağı.
- Notlar: N1 inceleme/aksiyon oluşturma insan aktör istemiyor; N3 açık LOW/MEDIUM olay PASS (şiddet politikası yok); N5 defter offline yalnız bellekte; başarı yolu PG testi olmayan kritik dallar var (ayrıntı kanıt dosyasında).
- Açık insan/uzman kapıları: koşullu kalkış politikası, yasal sertifika envanteri, acil durum/tatbikat kaynağı (yok → RELEASE erişilemez), römorkör hava durumu kaynağı (römorkaj başlatma erişilemez), şiddet politikası, anonim bildirim geçidi, gizli bildiren denetim bağlantısı, yerel STT + DPIA, kontrollü kopya baskı, drydock kapsam kataloğu, kalıcı offline defter. Hiçbir onay iddia edilmiyor.
- Sıradaki: S10; S6 DEV-101/102 S10 ile gelecek.

## S8 kabul edildi — notlarla (20.11.2026)

**Canonical ilerleme: 80 iş / 654 SP / 970 SP = %67,42** (önceki: 67 iş / 530 SP, %54,64). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, S5 8/69, S6 7/71 (87 SP'nin), S7 13/121, **S8 13/124** kabul.

- Hedef: PR #46 head `32197ae` → main `aba6e23`. CI push `44727495974` + pull_request `44727506220` yeşil; critical-write kapsama kapısı `PASS_ACTUAL_CURRENT_CRITICAL_SCOPE` 231/231.
- Bağımsız S8 QA: 3 tur (fed55e6 RED; 6500490 kod düzeltmeleri doğru, kabul CI'a bağlı; 6500490..32197ae **ACCEPT-WITH-NOTES ×13**), engelleyici yok — [kanıt](evidence/s8-20261120-32197ae/qa/s8-gate-independent-review.md), [faz raporu](phases/S8-GATE-20261120.md).
- Kabul: DEV-052, 053, 054, 055, 056, 057, 087, 088, 103, 107, 108, 109, 110.
- Teslim: ekipman hiyerarşisi, bakım planı + tetik, ölçüm noktası modeli, iş emri erteleme yönetişimi (insan aktör zorunlu); iş emri yürütme + kanıt, offline yürütme, düşük stok/teknik otomatik talep (ERP dışa aktarım yalnız `APPROVED_FOR_ERP_EXPORT`); kritik arıza yaşam döngüsü, servis/mühendis raporu bağlantısı, PMS Command Center (`EQUIPMENT_CRITICALITY_UNKNOWN`); römorkaj operasyon planı, risk + brifing, filo High-Risk Work istisna görünümü (açık `QUIET`).
- Notlar: `TestRunMarkers.cs:28` marker yazma hatası testi düşürüyordu (bu dalda ayrı commit ile düzeltildi); API kapı süresi 3000 s, pay ~1,5x — shard süreleri izlenmeli; PTW yoksa `UNKNOWN`; ölçüm eşikleri yalnız tenant yapılandırmalı, aksi `UNCONFIGURED`.
- Açık insan/uzman kapıları: erteleme politikası/azami uzatma, kritiklik katalogları, ölçüm eşikleri, iş emri tipine göre zorunlu kanıt setleri, PTW kaynağı, gerçek ERP entegrasyonu. Hiçbir onay iddia edilmiyor.
- Sıradaki: S9; S6 DEV-101/102 ayrı dalda devam.

## S8 entegrasyon paketi — yerelde doğrulandı, kabul edilmedi (20.11.2026)

Dal `integration/s8-bundle-20261120` (main `021e8ed` üstüne S7 kabul kaydı + S8 WP-A/B/C/D). Canonical ilerleme değişmedi (67 iş / 530 SP / %54,64); S8 kapısı CI + bağımsız QA sonrası.
- S1 kapsamı 224 mutasyon / 216 kritik rota / 231 kritik operasyon (main 190/181/191).
- Entegrasyon: PMS komuta merkezi gerçek iş emri durumu ve kritik yedek boşluğu kaynaklarına bağlandı (izin yok → ACCESS_REQUIRED, okunamaz → UNKNOWN); briefing readiness kategorisi testleri sıkılaştırıldı; snapshot birleşik modelden yeniden üretildi.
- Yerel: Release build 0 uyarı, has-pending-model-changes temiz, Domain 1427, Persistence birim 106, API birim 379, script 591 (11 skip), lint/typecheck temiz, vitest 2058/2067 (9 bilinen Node22 `offline-shell-build` ortam hatası). PostgreSQL entegrasyon: yalnız CI.
- [Faz raporu](phases/S8-BUNDLE-20261120.md). Açık uzman kapıları WP raporlarında; hiçbir onay iddia edilmiyor.

## S7 kabul edildi — notlarla (20.11.2026)

**Canonical ilerleme: 67 iş / 530 SP / 970 SP = %54,64** (önceki: 54 iş / 409 SP, %42,16). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, S5 8/69, S6 7/71 (87 SP'nin), **S7 13/121** kabul.

- Hedef: PR #45 head `a7b2730` → main `021e8ed`. CI push `44644334404` + pull_request `44644347908` yeşil; critical-write kapsama kapısı `PASS_ACTUAL_CURRENT_CRITICAL_SCOPE` 191/191.
- Bağımsız S7 QA: 3 tur (2750d2c RED; d87b99f RED; a7b2730 **ACCEPT-WITH-NOTES ×13**), engelleyici yok — [kanıt](evidence/s7-20261120-a7b2730/qa/s7-gate-independent-review.md), [faz raporu](phases/S7-GATE-20261120.md).
- Kabul: DEV-047, 048, 049, 050, 051, 083, 084, 085, 086, 104, 105, 106, 112.
- Teslim: crew roster/profil, sertifika/endorsement, eğitim-pozisyon/yetkinlik kapısı, crew uygunluğu + Safe Manning (bayrak muafiyeti yalnız sertifika boşlukları, STCW Art. VIII), crew gizlilik regresyonu; römorkör atama/çakışma, operasyon readiness (GO yalnız READY), tow ekipmanı ve crew/towage yetkinliği; ön-survey kontrol listesi, risk değerlendirme alanı + şablon kütüphanesi, survey planner filo takvimi.
- Notlar: DEV-050 onayları neden kodu başına, master/CE kontrolü İngilizce metne dayalı; DEV-084 GO için haberleşme/hava kaynakları gerekir; DEV-104 öncül DEV-060/061 numaralandırma sorusu; varsayılan risk matrisi yok (50.01 p37/N06), APPROVE yalnız inceleme; survey şablonları STARTER_UNAPPROVED, fit asla FIT değil; crew çevirileri makine yazımı.
- Açık insan/uzman kapıları: CrewAuthority/TugOperationsAuthorities atamaları, çalışma/dinlenme kaynağı (58.04), haberleşme/hava kaynakları, bayrak muafiyeti süreç sahibi, onaylı STCW/yetkinlik kataloğu, MSMD kayıtları, yayımlanmış RiskMethod, HSE-G01..G08, onaylı klas/bayrak ön-survey şablonları, voyage modülü. Hiçbir onay iddia edilmiyor.
- Sıradaki: S8; S6 DEV-101/102 ayrı dalda devam.
## S6 kabul edildi — notlarla, kısmi (20.11.2026)

**Canonical ilerleme: 54 iş / 409 SP / 970 SP = %42,16** (önceki: 47 iş / 338 SP, %34,85). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, S5 8/69, **S6 7/71** (87 SP'nin) kabul.

- Hedef: PR #44 head `5a96c16` → main `7b0504e`. CI push `44606147317` + pull_request `44606162275` yeşil.
- Bağımsız S6 QA: 4 tur (e6a8cdd RED; 1d0cf43 ve b95626a DEV-101/102 RED; revert 5a96c16 **ACCEPT-WITH-NOTES ×7**) — [kanıt](evidence/s6-20261120-5a96c16/qa/s6-gate-independent-review.md), [faz raporu](phases/S6-GATE-20261120.md).
- Kabul: DEV-043, 044, 045, 046, 081, 082, 100. **Kabul edilmedi: DEV-101, DEV-102** — yaşam döngüsü işi iki kırmızı CI denemesinden sonra (`ShipOpsLifecycleTests.cs:47`, `:81`) geri alındı; `feature/s6-wpd-ship-ops-20261119` dalında PG yeniden üretimi bekliyor.
- Teslim: sertifika merkezi + yenileme (≥3 kişi SoD, değişmez supersession), dijital PDF OCR yardımı + sentetik golden set (P=1,000 R=0,853), römorkör iş talebi + pano, yakıt/bunker/BDN/ROB defteri (otomatik düzeltme yok).
- Açık insan/uzman kapıları: görüntü OCR motoru + gerçek korpus, düzenleyen/otorite doğrulaması, tank/tedarikçi/BDN kaynakları, SOF imza yetkisi, LoH değerlendirmesi, yardım edilen gemi modeli. Hiçbir onay iddia edilmiyor.
- Sıradaki: S7 paketi kapıda.
## S5 kabul edildi (20.11.2026)

**Canonical ilerleme: 47 iş / 338 SP / 970 SP = %34,85** (önceki: 39 iş / 269 SP, %27,73). S0 13/53, S1 7/50, S2 6/42, S3 7/66, S4 6/58, **S5 8/69** kabul.

- Hedef: PR #43 head `08834cd` → main `fcbf36e`. CI push `44577141890` + pull_request `44577156313` yeşil.
- Bağımsız S5 QA: 3 tur (6453c32 RED; 776f5cd tek test kırmızı; 08834cd **ACCEPT-WITH-NOTES ×8**), engelleyici yok — [kanıt](evidence/s5-20261119-08834cd/qa/s5-gate-independent-review.md), [faz raporu](phases/S5-GATE-20261120.md).
- Teslim: kurulum sihirbazı kritik alanları, uygulanabilirlik override (60.03; yetki politikası olmadan hiç etkinleşmez), taslak kontrol adayları, uyum pasaportu, römorkör rol bağlamı, noon/güverte referansları + yalnız Master-onaylı aşağı akış özeti, makine günlüğü → iş emri/arıza bağlantıları.
- Açık insan/uzman kapıları: OVERRIDE_AUTHORITY politikası/yetki sahipleri, 54.01 tazelik politikası, kritiklik kaynağı, voyage modülü, rol kataloğu, Master/C/E atamaları, 65.02 pilot UAT. Hiçbir onay iddia edilmiyor.
- Sıradaki: S6 (87 SP) kapıda.
## S4 kabul edildi (19.11.2026)

**Canonical ilerleme: 39 iş / 269 SP / 970 SP = %27,73** (önceki: 33 iş / 211 SP, %21,75). S0 13/53, S1 7/50, S2 6/42, S3 7/66, **S4 6/58** kabul.

- Hedef: PR #42 head `afc0798` → main `d88527f`. CI push `44546185031` + pull_request `44546308435` yeşil (gerçek-PG integration + critical-write audit kapısı, vitest + kaos paketi, Playwright, lint/typecheck).
- Bağımsız S4 QA: tur 1 (85a31a9) kayıtsız audit kodları nedeniyle RED; tur 2 DEV-033…DEV-038 hepsi **ACCEPT-WITH-NOTES**, engelleyici yok — [kanıt](evidence/s4-20261119-afc0798/qa/s4-gate-independent-review.md), [faz raporu](phases/S4-GATE-20261119.md).
- Teslim: kalıcı şifreli offline kuyruk + `/api/v1/sync/operations` uzlaştırma (Crew/Tug/Daily), çatışma merkezi `/app/offline-conflict-center`, sessiz saatli bildirim/eskalasyon, sağlık panosu göstergeleri, CHAOS-01..10 offline regresyon paketi.
- Açık notlar (engelleyici değil): kaynak-sırası yalnız UI'de, ikinci aktör anahtar testi yok, dosya servisi probe edilmiyor, kaos paketi test-double ile.
- Pilot/SME/dilbilimci/AT onayı yok ve iddia edilmiyor.
- Sıradaki: S5 (69 SP) üç paket halinde yazılıyor.

## S3 kabul edildi (19.11.2026)

**Canonical ilerleme: 33 iş / 211 SP / 970 SP = %21,75** (önceki: 26 iş / 145 SP, %14,95). S0 13/53, S1 7/50, S2 6/42, **S3 7/66** kabul.

- Hedef: PR #41 head `0111b0b`, main'e `3a2d190` olarak birleşti. CI push run `44537512218` ve pull_request run `44537584128` tamamlandı, **success**.
- Bağımsız S3 QA: tur 1 (`9323c52`, run `44526997373` kırmızı; B1 gizlilik, B2 retire false-green) **kabul edilmedi**. Tur 2: DEV-026 **ACCEPT-WITH-NOTES**, DEV-027…DEV-032 **ACCEPT**, engelleyici yok — [kanıt](evidence/s3-20261119-0111b0b/qa/s3-gate-independent-review.md), [faz raporu](phases/S3-GATE-20261119.md). Tur 2 incelemecisinin ilk CI iddiası erkendi; koordinatör birleştirme öncesi `gh` ile yeniden doğruladı.
- Açık notlar (engelleyici değil): idempotency anahtarı 8 saat TTL sonrası yenilenir (mükerreri yalnız sunucu sürüm kontrolü önler); bayt olmayan özel alanlar TTL/sahip kapsamında sessionStorage'da; retire kontrolü head + RETIRE olayı (RETIRED terminal); lifecycle toplama önceliği açık uzman kararı `S3-WPA-LIFECYCLE-AGG-01`; 62.01 yayın çitleri yok; `control.approve` operatör tanımı gerekir; orphan taraması bellekte; Tug/günlük: S3 teslimatı yok.
- Pilot/SME/dilbilimci/AT onayı yok ve iddia edilmiyor.
- Sıradaki: S4 paket kapısı (`integration/s4-bundle-20261119`) ve S3 açık notları.

## S2 kabul edildi (19.11.2026)

**Canonical ilerleme: 26 iş / 145 SP / 970 SP = %14,95** (önceki: 20 iş / 103 SP, %10,62). S0 13/53, S1 7/50, **S2 6/42** kabul.

- Hedef: main `55d5e1f` (PR #39 birleşimi). CI run `44510977746` yeşil (backend unit + gerçek-PG API integration + critical-write audit kapısı, vitest, Playwright desktop+mobile, lint/typecheck).
- Bağımsız S2 QA: DEV-020…DEV-025 hepsi **ACCEPT-WITH-NOTES**, engelleyici yok — [kanıt](evidence/s2-20261119-55d5e1f/qa/s2-gate-independent-review.md), [faz raporu](phases/S2-GATE-20261119.md).
- 19.11'de main'e giren paketler: #38 (DEV-024 QA notları, axe-core a11y kapısı), #39 (58.03 uç nokta profil sicili, 52.02 hesap/üyelik, 58.02 kontrollü belge + kanıt zinciri).
- Açık notlar (engelleyici değil): 54.01 tazelik politikası sicili yok (tazelik UNKNOWN), Today viewState Partial, 54.02 effective-menu / 60.03 WhyNode sonraki işler, axe kapsamı tek rota (takip paketi), 15 ek dilin dilbilimci incelemesi yok.
- Pilot/SME/dilbilimci/AT onayı yok ve iddia edilmiyor.
- Sıradaki: S3 backlog (DEV-026…) ve QA düşük-not takip paketi.

## S3 paket entegrasyonu — WP-A/WP-B/WP-C (19.11.2026)

`integration/s3-bundle-20261119` (taban `55d5e1f`): WP-A `0c4b6a7`, WP-B `fa7a510`, WP-C `67f2469` yerel olarak birleştirildi; yalnız 17 i18n kataloğu çakıştı (anahtar birleşimi, tüm dillerde aynı anahtar kümesi). OpenAPI Release host'tan yeniden dışa aktarıldı (değişiklik yok). Yerel: build 0 uyarı, bekleyen model değişikliği yok, domain 1052/1052, API unit 301/301, persistence unit 83/83, endpoint profile 15/15, python 589/591 (2 Windows ACL testi yük altında; dosya tek başına 24/24), vitest 1843/1852 (yalnız Node 22'de bilinen `offline-shell-build.test.ts`). PG integration, Playwright, CI, bağımsız QA **DEFERRED**. S3 paketleri yazıldı; S3 **kabul edilmedi**, accepted SP +0.

## S3-WPA — DEV-026/DEV-027 kabul boşlukları (19.11.2026)

`/api/v1/requirements` okuma projeksiyonu (yaşam döngüsü qualification head'den türetilir, saklanmaz), sessiz üzerine yazma/409 testleri, UNKNOWN qualification zarfının reload'da korunması, requirement ekranında lifecycle görünürlüğü, DEV-027 altı predicate golden seti (57 vaka) ve DEV-020 UNKNOWN→REVIEW_REQUIRED testleri. Yerel: build 0 uyarı, domain 1016/1016, persistence unit 83/83, API unit 276/276, endpoint profile 15/15, python 37/37, frontend typecheck/lint/ilgili vitest 87/87. PG integration (16 yeni vaka), CI, QA **DEFERRED**; accepted SP +0. Dal `feature/s3-wpa-requirement-applicability-20261119`. [Rapor](phases/S3-WPA-20261119.md).

## Paralel S2 planlama, tema ve katalog alt paketleri (17–18.11.2026)

_18.11.2026 entegrasyonu: ayrı oturumda yazılan bu kayıt `foundation/s2-integration-20261118` dalına cherry-pick ile alındı; planlama manifesti `sources/2026-11-15/planning-manifest.json` yoluna taşındı. Entegrasyon testleri DEFERRED / NOT RUN._

**17.11.2026:** Yeni analiz seti için kaynak bağlı planlama eki yazıldı: **42 Word + 1 HTML**, 42 geliştirme paketi, G01–G26 / X01–X07 / S01–S09 sahiplik eşlemesi. Mevcut S0/S1 mühendislik kabulü **103 / 970 SP, 20 / 121 iş; ayrı ekran kabulü 0 / 196** olarak korunur. Bu çalışma yeni kabul puanı eklemez.

Yeni plan; exact API profilleri ve kalıcı retry, IAM Rev4 action/epoch, tek LegalEntity/Vessel, personel→teknik/risk/mevzuat→Ship/Tug kaynak zinciri, kurum içi/self-hosted üretim, offline sınırları, TR/EN/erişilebilirlik ve gerçek kanıta bağlı release kapılarını içerir. S2 DEV-020–025 için 42 SP kaynak bağı çıkarıldı; ilk uygulama DEV-020 gemi/profil akışıdır.

İnceleme kapsam ve owner ifadeleri ile seçilmiş sözleşme paragraflarına dayanır. 146.506 dolu paragrafın bütün sicil/FR/TC/action satırları semantik olarak doğrulanmadı. Eski revizyon atıfları, 61.01 dosya adı/iç sürüm farkı ve exact alan/endpoint eşlemesi açık takiptir. Aktif FTS araması artık yeni42DOCX kaynağını da içerir; eski aynı numaralı adaylar yalnız referans modunda bulunur. Kaynak araması başarılı oldu; test/bağımsız kabul yerine geçmez.

İlk analiz incelemesinde kaynak/metin ve SHA256/byte/konum metadata üretimi yapıldı; devamında tema, kaynak araması, domain ve profil UI kodu yazıldı. Test/build/typecheck/Playwright, bağımsız QA ve CI **DEFERRED / NOT RUN**; prototip çalıştırılmadı. Sonraki adım DEV-020 native Fleet producer ve exact owner/profile/trace uzlaştırması. S1 PR/merge/main CI yayın uzlaştırması ayrı korunur.

**Tema eki — 17.11.2026:** Kullanıcının shadcn b3Zheoix4U presetiyle ortak tema altyapısı yazıldı: açık/koyu/sistem, Zümrüt/Okyanus/Grafit, yerel tercih ve sekmeler/OS eşitlemesi, ilk boyama ve offline bootstrap. 6 davranış + 1 offline test kaynağı eklendi. Modül CSS/grafik renklerinin tam geçişi, font/icon/stil geçişi ve gerçek kontrast/browser kabulü açık. Lint/typecheck/build/test/QA/CI **DEFERRED / NOT RUN**; accepted SP eklenmedi. [Görev](tasks/theme-foundation-01.md) · [Rapor](phases/THEME-FOUNDATION-01.md).

**S2 geliştirme — 17.11.2026:** DEV-020 için kaynak bağlı temel alt paketi yazıldı. Yeni42DOCX dahil181.464 adresli kayıt aramada; iç Fleet tamlık politikası ve kayıtlı kaynak/gözlem zamanı özeti eklendi. 8 domain +4 Python +2 UI test kaynağı yazıldı, çalıştırılmadı. Katalog/schema/source registration ve aynı-kesit yetki/lineage producerı henüz yok; hesaplayıcı public quality alanına bağlanmadı. DEV-020/S2 tamamlanmadı; accepted SP +0. Dal `foundation/s2-analysis-20261117`. [Görev](tasks/s2-profile-foundation-01.md) · [Rapor](phases/S2-PROFILE-FOUNDATION-01.md).

**18.11.2026 — katalog persistence:** Boş/kısmi Fleet katalog taslağı, immutable revizyon/komut sonucu, tenant/prior FK, serializable audit ve replay katmanı yazıldı. Opsiyonel fixture boş ve doğrulanmamış kalır; normal seed/startup değişmedi. 6 domain metodu /9 senaryo ve10 PostgreSQL integration metodu yazıldı; çalıştırılmadı. Migration designer/snapshot uzlaştırması, gerçek PostgreSQL doğrulaması ve yetkili host/source governance açık. Yeni kabul puanı yok. [Görev](tasks/s2-fleet-catalog-draft-01.md) · [Rapor](phases/S2-FLEET-CATALOG-DRAFT-01.md).

**18.11.2026 — PLAN-1511-5201-01 (52.01 temeli):** LEAD-5601-D01 uygulandı: mevcut `Company` kaydı ikinci tablo açılmadan 52.01 LegalEntity'ye genişletildi (eski şirketler Draft, bilinmeyen değerler boş). Tek Person master (`crew.Persons`), tipli/tarihli tanımlayıcı ve roller, alan/kaynak revizyonları, employment, planlanan atama ve plandan ayrı fiilî olaylar; ücret/bordro alanı yok. 13 audited HR komutu + 9 okuma, OpenAPI ve 17 katalogda salt okunur şirket özeti. Hedefli testler gerçekten koştu ve geçti: domain 13/13, PG persistence 7/7, HR API 2/2, S1 kapsam/yetki 6/6, Diagnostics/Serializable/mimari 10/10, PostgresSeed+ModelParity 13/13 (seed sayımı 103→113), frontend 30/30 + typecheck/lint. Tam suite, Playwright, CI ve bağımsız QA koşmadı; accepted SP +0. Dal `feature/plan-5201-legal-entity-20261118`. [Görev](tasks/plan-1511-5201-01.md) · [Rapor](phases/PLAN-1511-5201-01.md).

**18.11.2026 — PLAN-1511-5201-01 QA takibi:** Bağımsız QA PASS-WITH-NOTES; lider kararları uygulandı: gerekçe saklama (52.01 paragraph:50; audit dışı, yalnız detay okumaları), tanımlayıcı değeri varsayılan maskeli (yeni `hr.legal_entity.identifier.read`), fiilî olay anahtarı kırpma + eşzamanlı yakınsama, rol iptali (gerekçe/SoD, exclusion dışı) ve end/cancel gemi kapsamı, tüzel kişi dönemi/Employer rolü Active employment kapsaması. Additive migration `20261118202721_Hr5201QaFollowUp`; S1 129/121/131. Koşan: Release build, domain 16/16, Serializable 2/2, MigrationIdOrdering 7/7, frontend tsc + 140 vitest. Docker motoru yanıt vermediği için PG/API hedefli testleri BLOCKED (yazıldı, koşmadı). Accepted SP +0.

**18.11.2026 — DEV-020 alan provenance/tazelik (S2-DEV020-01):** Profil alan değer sürümü (immutable revizyondan türetilir), append-only audited alan kaynak beyanı, sunucu hesaplı nedenli tazelik (onaylı politika yokken UNKNOWN) ve TR/EN profil paneli. Migration `20261118170000_VesselProfileFieldSources`. Yerel gerçek sonuçlar: build 0 uyarı; domain 786/786; persistence unit 75/75, integration 95/95; API yeni 8/8, profil filtresi 52/52, S1 6/6, Diagnostics 6/6; vitest yeni 8/8, etkilenen 297/297; lint/typecheck/build geçti. Tam API suite/Playwright/QA/CI yapılmadı; accepted SP +0. [Görev](tasks/s2-dev020-01.md) · [Rapor](phases/S2-DEV020-01.md).

**18.11.2026 — DEV-024 kritik durum açıklaması (S2-DEV024-01):** Onboarding, profil tazeliği ve uygulanabilirlik için ortak kaynak/gerekçe/tazelik/engel açıklaması (`GET /vessels/{id}/critical-states`); sahip detay yetkisi olmayan okuyucuya sunucu tarafında STATE_ONLY redaksiyon, uygulanabilirlik kapısı yoksa bileşen yok; paylaşılan React bileşeni ve 17 katalog. Yerel gerçek sonuçlar: build 0 uyarı; domain 795/795; API DEV-024 5/5, DEV-020 9/9, Diagnostics 6/6, S1 5/5, onboarding/passport 14/14; persistence SecurityEvent 7/7; lint/typecheck/build geçti; vitest yeni 7/7, etkilenen 227/227, tam 1721/1723 (2 zaman aşımı, 30 s ile geçti); Playwright onboarding 4/4 (mock). Tam API suite/QA/CI yapılmadı; accepted SP +0. [Görev](tasks/s2-dev024-01.md) · [Rapor](phases/S2-DEV024-01.md).
**18.11.2026 — PLAN-1511-5501-SLICE-01 metrik/scalar sözleşmesi (LEAD-5601-D02):** 55.01 metrik sicili (kimlik, sürüm, sahip, birim, kaynak projection, küçük grup eşiği, tazelik kuralı, izinli kitle/eylem), `contracts/metrics.v1.json` ve `GET /api/v1/metrics/definitions|scalar` yazıldı. Scalar yalnız aktörün o an okuyabildiği kayıtlar üzerinden hesaplanır; eksik/gizli kaynak UNKNOWN/PARTIAL, küçük grup ve tamamlayıcı hücre SUPPRESSED döner, sıfır uydurulmaz. 3 referans scalar (onboarding review/UNKNOWN alan, beyan edilmiş mürettebat kişi sayısı) ve tipli frontend istemcisi. Hedefli testler gerçekten koşturuldu: domain 8/8, API gerçek PG 5/5, Diagnostics 6/6, S1 envanter 1/1, frontend istemci 3/3, typecheck/lint exit 0. Bağımsız QA PASS-WITH-NOTES; düzeltmeler uygulandı (profil yok -> SOURCE_NOT_COLLECTED, bozuk profil -> SOURCE_UNREADABLE, crew örtüşme farkı bastırma, crew v2 "herhangi durum", istemci invariant'ları, audit 503 testi): domain 11/11, API gerçek PG 8/8, Diagnostics 6/6, vitest 5/5, typecheck/lint exit 0. Tam suite/CI **DEFERRED**; accepted SP +0. [Görev](tasks/plan-1511-5501-slice-01.md) · [Rapor](phases/PLAN-1511-5501-SLICE-01.md).

**18.11.2026 — PLAN-1511-5601 kapsam uzlaştırması:** 42 belge (exact yol+SHA256) ve 42 G/X/S kalemi sahip paket, önkoşul/bağımlı paket ve kanonik DEV/T-S eşlemesiyle kaydedildi. 7 kalemin kanonik işi yok (G11, G16, G23, S04–S06, S09). 17 çakışma/supersede ve 8 boşluk karar önerisi olarak yazıldı. Mainde 23 paket kısmi, 19 paket karşılıksız (grep, doğrulanmadı). Önerilen sıra: 5202 → 5802 → 6503+DEV-025 → 5401/5201. Yalnız doküman; yeni iş/SP/kabul yok, kontroller DEFERRED. [Görev](tasks/plan-1511-5601-01.md) · [Rapor](phases/PLAN-1511-5601-01.md).

[Analiz raporu](phases/ANALYSIS-20261115-01.md) · [42 paketlik plan](tasks/analysis-20261115-01.md) · [Kaynak manifesti](sources/2026-11-15/planning-manifest.json) · [Canonical kayıt](project-status.json)

---

**17 Kasım — 15.11 ek analizleri aktif kaynak zincirine alındı; S2 bağlam alt
paketi yazıldı, kabul açık.** 42 DOCX ve bir güncel TR/EN prototip eklendi. Önceki
269 kaynak byte olarak değişmedi; yeni baseline312 dosya/182.283 bölüm/0 mismatch
ile doğrulandı ve dört GitHub-uyumlu parçaya ayrıldı. Yeni kaynak, aktif şirketin
vessel owner/operator/CompanyId alanından türetilemeyeceğini belirledi. S2 global
bağlamı server-provisioned aktif şirket, bağımsız yetkili vessel, Ship/Tug modu,
rol ve bağlantı olarak genişletildi; eksik şirket Unavailable, geçersiz şirket503
olur. İki yeni label17 dilde eklendi. Ürün testleri/build/Playwright **DEFERRED**;
canonical20 iş/103SP (%10,62) değişmedi, push/PR/merge yok.
[Kaynak sonucu ve ürün sınırı](phases/ANALYSIS-20261115-01.md).
Devamında 59.01 `paragraph:55` uygulandı: onboarding blockerları exact vessel,
alan, gerekçe ve gereken declaration/policy/evidence türünü taşır; tam beyan bile
nitelikli kanıt olmadan doğrulanmış/ready gösterilmez. Subject ID UI'a taşınmaz,
yeni blocker metinleri17 dilde tamamlandı. Test yürütme yine büyük kapıya ertelendi.

**13 Kasım — taşma düzeltmesi önizlemede; büyük faz kapısı açık.**
Kullanıcının Bugün ekranı geri bildirimi giderildi: uzun araç kod/adları kart
sınırında kırılır; ortak Card/Button ile tam genişlikte alt aksiyon, ortak
EnterprisePagination/EnterpriseActions ve ekranı aşmayan grid kullanılır.
Tam değerler ve erişilebilir adlar korunur; genel yatay taşmayı gizleyen kural,
veri filtreleme veya onay/durum değişikliği eklenmedi. Düzeltme açık yerel
önizlemeye aktarıldı; HTTPS sayfası200 ve yeni derlemenin HTML eşitliği doğrulandı.
Önizleme derlemesi5,732s PASS; bu sonuç test veya faz kabulü değildir.

Yeni2 TR/Arapça bileşen varyantı ve1365/580/390/320px gerçek yerleşim/klavye
regresyon kaynağı yazıldı, **DEFERRED**. Görsel taşmama ölçümü henüz yapılmadı.
İlgili iş: [TODAY-VESSEL-REFLOW-01](tasks/TODAY-VESSEL-REFLOW-01.md).

Özgün002 kapısında lint42,576s/tip13,072s PASS, uygulanabilir Windows+Linux
protokol birleşimi233 kimlik (Python135 + Node98) PASS. Tam bileşen paketi
**1660 =1659 PASS/1 FAIL**, pending/todo/unhandled0,295,006s; failfast nedeniyle
büyük kapı build/taraması başlamadı. Profil geçmişi satırını eşzamanlı arayan
assertion dar çalışmada yeniden üretildi; satırın yetkili asenkron okumasını
bekleyen düzeltme aynı tek vakada **1/1 PASS**,16,195s,0unhandled.
Diğer79 vaka bu dar koşuda seçilmedi; bu sonuç tüm1660 paketi geçirmiş sayılmaz.
[İş ve kabul sınırı](tasks/PROFILE-HISTORY-ASYNC-ASSERTION-01.md).

Backend002 bağımsız doğrulaması1067/1067 birim,79/79 PostgreSQL ve884/884 API
PASS olarak korunur; yeni ön yüz kaynakları bu sonuçların yürütme hedefi değildir.
Yakalama gizliliği14/14 saf regresyon PASS; tanınmayan bileşen başlıkları yalnız
sayılır, özel metin veya ayrı digest saklanmaz. Senaryo satırlarının1660/1660
özetiyle eşitliği doğrulandı; protokol kimlik kapıları gevşetilmedi.

**Canonical20/121 iş,103/970SP (%10,62),0/196 ayrı ekran değişmedi.** S0/S1
kabulü korunur; S2'nin6 işi/42SP'si adaydır. Yeni PR/push/merge yok. Kalan:
yeni ön yüz paketinin kaynak incelemesi ve faz sonunda tam regresyon/taze build/
tarama; genuine/register/TLS/S2 sonlu gözlemleri; bağımsız aynı-hedef QA ve required CI.
Paralel ajanlar kullanım sınırı bildirdi; yeni ajan/hesap denemesi yapılmadı,
bağımsız kabul henüz verilmedi. Aşağıdaki13:52 ve önceki hedefler tarihseldir.

**13 Kasım — 13:52 UTC devam kontrol noktası; faz kabulü açık.**
Güncel birleşmiş ürün hedefi `002a931` üzerinde backend kapısı gerçek çalışmayla
tamamlandı ve ayrı ajan tarafından bağımsız doğrulandı. Bu sonuç, yerel backend
alt paketine aittir; tüm Foundation paketi, S2 sprinti veya release tamamlanmış
sayılmıyor. **Canonical ilerleme20/121 iş,103/970SP (%10,62); ayrı kabul edilmiş
ekran0/196.** S0 ve S1 kabul edildi; S2'nin6 işi/42SP'si aday kapsam olarak duruyor,
S2 kabulü henüz0SP. Yazılan kod miktarı kabul yüzdesi yerine kullanılmıyor.

| Güncel002 doğrulaması | Gerçek sonuç |
|---|---|
| Release derlemesi | PASS;85,273s |
| Birim testleri |1067/1067 PASS: Persistence75 +Domain756 +API236; fail/skip0 |
| Gerçek PostgreSQL integration |79/79 PASS;314,538s; fail/skip0 |
| Tam API integration |884/884 PASS;1089,756s; dört ayrık/tam shard221'er vaka; fail/skip0 |
| Kritik HTTP/audit kapsamı |107 route template;117 gerekli/gözlenen/audit edilmiş işlem,0 invalid;884 API vakasının alt kümesi |
| Migration-model | PASS;11,683s |
| Ön yüz002 | **NOT_STARTED**; lint/tip/protokol/bileşen/build/tarama için yeni sonuç yok |
| Genuine/register/TLS ve S2 sonlu gözlemler002 | **NOT_STARTED**;21 adımın gerçek gözlemi0 |

Backend yürütmesi06:16–06:42 UTC arasında tamamlandı. Sonrasında kaynak2808/2808
Git blob'u, dört araç hashi,858 kritik capture dosyası ve model kontrolünden sonra
üretilen eksiksiz181 public Release dosyası bağımsız eşleştirildi. Bu181 manifesti
özgün002 çıktısıdır; eski2b/116 sonuçları yeniden etiketlenmedi. Bu koşunun sahipli
Clam/S3 servisleri ve geçici ortam dosyası kaldırıldı. Önceden var olan üç Clam
konteyneri başka koşulara ait olduğundan korundu; genel temizlik yapılmadı.

Windows private-root düzeltmesi `90ee741` ile owner+DACL kapsamına daraltıldı;
SACL okunmuyor ve parent ACL değiştirilmeden bırakılıyor. Normal merge `002a931`
ve dar özgün Windows regresyonunda1 PASS kaydı var; bu dar sonuç, tamamlanmamış
tam Windows+Linux protokol birleşiminin yerine geçmiyor.

Ön yüzün önceki002 hazırlığı, çalışma başlamadan yakalama gizliliğindeki
**PRIV-CAP-S01/S02** kaynak bulguları nedeniyle durduruldu: tanınmayan runtime
test adları ve özel hata/stack verilerinin ayrı digest'leri kalıcı kanıta
aktarılmamalı. Eski17 dosyalık paket korunuyor. Ayrı `frontend-v2` düzeltmesi bu
kontrol noktasında yazılıyor; kaynak dondurma/bağımsız inceleme, saf yakalama
testleri ve tam ön yüz kapısı henüz tamamlanmadı. Gerçek002 ön yüz yürütmesi yok;
önceki hedeflerdeki PASS/FAIL sonuçları aşağıda kendi hedeflerinde kalıyor.

S2 yardımcılarının002 hedefindeki10/10 saf testi0,527s PASS; **genuine gözlem
kredisi sağlamaz**. Yeni genuine hazırlığının7 dosyası ve S2'nin12 kaynak dosyası
bağımsız incelemeden geçti;27 kaynak pini ve673 seçilmiş ağaç girdisi eşleşiyor.
Yeni genuine worker'da artifact kopyası, private genesis, sağlayıcı veya tarayıcı
başlatılmadı. Gerçek400/no-write IMO doğrulaması da dahil21 sonlu adım, ancak aynı
yeni runId'ye bağlı ayrı yetki ve gerçek ortamla ölçülebilir; pilot/SME onayı
üretilemez.

Sıradaki sıra: yakalama gizliliği düzeltmesinin bağımsız incelemesi ve saf testleri;
tam lint/tip, Windows+Linux protokol birleşimi, bileşenler, taze build ve
repository/client taramaları; ardından taze tam unfiltered genuine/register/TLS,
S2 sonlu gözlemler, bağımsız son hedef QA ve merge öncesi gereken CI. Bunlar
kapanmadan yeni faz kabulü veya güvenilir bitiş tarihi verilmiyor.

13:53 UTC salt okunur GitHub kontrolünde PR16 hâlâ draft/open (`32ff1d0`),
main `856f75e`; yeni push/PR/merge yok. Aktif ajan çalışması13:52 UTC'de yeniden
başladı.06:42'de biten backend sonucu korunmuş kanıttır; aradaki süre kesintisiz
çalışma veya kurulmuş7/24 host olarak sunulmuyor. Kalıcı host/kullanım bütçesi
kurulumu tamamlanmış değil.

Aşağıdaki tarihlendirilmiş kayıtlar tarihsel kontrol noktalarıdır; önceki
“güncel”/“sıradaki” ifadeleri yazıldıkları hedef ve anı anlatır. Yeni durum üstteki002
kontrol noktasıdır; özgün kanıtlar ve başarısızlıklar değiştirilmedi.

**13 Kasım — son gerçek doğrulama ve kalan engel:** `2b1e7b3` backend kapısı
bağımsız doğrulandı: Release74,950s; **1067/1067 birim**, **79/79 PostgreSQL**
(296,995s), **884/884 API** (958,104s), fail/skip0. Dört ayrık shard221'er vaka;
kritik117 işlem mevcut884 içindeki audit alt kümesidir. Model10,333s PASS.
Önceki27 CE/Profil hatası iki test yardımcısının receipt-audit eşlemesinde dar
reproduction ile doğrulandı; audit biçimi veya gizlilik zayıflatılmadan düzeltildi.
Sahipli Clam/S3/privateenv kaldırıldı; özgün136 Release dosyası değişmedi.
Sonraki45 public BuildHost dosyası ayrı181-dosyalık ek manifestte kaydedildi;
özgün manifest ve gerçek çalışma hedefi yeniden yazılmadı.

`116701b` ön yüzde lint44,837s ve tam tip kontrolü17,799s **PASS**, tanı0.
Windows protokolünde `test_bundle_object_root.py:245` konumundaki
`test_windows_native_fresh_once_then_existing_exclusive_child_never_restricts`
**FAIL**: modül23 keşif,22 sonuç =18PASS/1FAIL/3POSIXskip; failfast nedeniyle
kalan vaka tamamlanmadı. Dış gözetici85,101s'te normal exit1, timeout yok.
Linux birleşimi/bileşen/build/tarama bu koşuda **NOT_RUN_FAILFAST**; eski
geçen sonuçlar yeni hedefte koşulmuş gibi sayılmadı. Dar tanı ve düzeltme sürüyor.

Profil history ilk400 yenilemesi, lint ve TypeScript düzeltmeleri normal geçmişle
birleşti. Ayrı yazım hedefindeki tip kontrolü27,117s PASS ve kaynak incelemeleri
korunur; bu sonuç tam tarayıcı kabulü değildir. Yeni genuine/register/TLS ve S2
21 sonlu gözlem bu pakette **başlamadı**. S2 saf10 testin2b hedefindeki1,209s
PASS sonucu ayrı yardımcı kanıtıdır. Backend2b→116 değişmeyen665girdi bağı için
bağımsız yeniden-kullanım incelemesi sürüyor; yeni backend yürütmesi iddia edilmez.

**Canonical20/121 iş,103/970SP (%10,62),0/196 ayrı ekran değişmedi.** Yeni
push/PR/merge yok. Sıradaki adım: Windows protokol hatasını düzeltmek, kalan
bileşen/derleme/tarama ve gerçek tarayıcı kapılarını kapatmak; bağımsız QA ve
required CI geçerse büyük PR ve normal merge. Aşağıdaki37e/0e sonuçları özgün
tarihsel hedeflerinde korunur.

**13 Kasım — yeni birleşmiş paketin gerçek kapısı:** `37e9c6f` hedefinde
36 dosyalık HRO/CE/Profil ve 5 dosyalık nesne-dizini düzeltmesi normal geçmişle
birleşti; önceki düzeltmelerin blob'ları korundu. Bu yeni kapı **FAIL/STOPPED**.
Backend Release (81,175s), **1067/1067 birim** ve **79/79 gerçek PostgreSQL**
(338,488s) PASS. Tam API **884 = 857 PASS / 27 FAIL / 0 skip**, 1033,914s;
dört ayrık/tam shard 221'er vaka, 38 yeni recovery satırının discovery'si tam.
27 hata, yeni CE17/Profil10 testinin receipt-audit yardımcılarında aynı
`Assert.Single` noktasında: CE53 / Profil47. Sunucunun audit kimliği ResourceId;
testin raw işlem anahtarı varsayımı kaynakta yanlış. Değer/neden dar gerçek
reproduction ile doğrulanmadan beklenti veya üretim kodu değiştirilmiyor.
HRO11 satırı geçti. Bu hedefte kritik117 ve model kontrolü **NOT_RUN_FAILFAST**;
eski64 sonuçları yeni koşu sayılmaz. Sahipli Clam/S3/privateenv temizliği PASS;
136 Release dosyası ve kaynak temizliği bağımsız tekrar doğrulandı.

Ön yüz manifest1/gizlilik8 PASS; **lint 11 hata + 6 uyarı**, 64,462s.
Tip/protokol/bileşen/build/tarama başlamadı. 1800s dış gözetici normal exit1 ile
77,585s'te kapandı; timeout yok. 12 sabit dosya hashi ve kilitli paketler
hazırlıkta doğrulandı; önceki yavaş/kesilen kopyalar PASS sayılmadı, bütün kurulu
dosyaların ayrı ayrı hash doğrulandığı iddia edilmez. Lint kuralları gevşetilmeden
17 kaynak tanısı sonraki ayrı kaynak hedefinde düzeltiliyor.

S2 saf yardımcı **10/10** gerçek PASS (1,201s; fail/skip/unknown0), gerçek tarayıcı
gözlemi değildir. İlk400 sonrası geçmiş paneli yüklenmesinin uzaması, ayrı
`0dd388d` üzerinde 3 dosyada düzeltildi; 3 regresyon kaynağı ve bağımsız SOURCE_CLEAR,
yürütme0. Bu değişiklik37e kapısında yok; sonraki lint düzeltmesiyle birleşecek.
Yeni tam genuine koşusu native FAIL nedeniyle başlamadı. **Canonical20/121 iş,
103/970SP (%10,62), 0/196 ayrı ekran aynı; yeni push/PR/merge yok.**

Aşağıdaki0e/64/AED sonuçları önceki hedeflere ait doğrulanmış alt paket ve tarihsel
kontrol noktalarıdır; yeni37e başarısızlığının yerine geçmez.

**13 Kasım — güncel teslim kontrol noktası:** native alt paket bağımsız doğrulandı;
canonical kabul **20/121 iş, 103/970 SP (%10,62), 0/196 ayrı ekran** olarak aynı.
Backend özgün `64a8442` hedefinde 1067/1067 birim, 79/79 gerçek PostgreSQL,
846/846 API ve bunun içindeki 117/117 kritik audit kapsamı PASS.
Frontend özgün `aedffd3` hedefinde 1566/1566 bileşen, 244/244 suite,
lint/tip/20 dosyalık üretim derlemesi PASS. 209 protokol kimliği platformların
uygulanabilir birleşiminde geçti; özgün platforma özel skip'ler korunur.
`0e197a2` üzerinde taze repository taraması **2784 dosya / 0 bulgu** ve aynı
20 üretim dosyasının taraması **0 bulgu**; 6 saf S2 yardımcı regresyonu PASS.
657 backend girdisi/8 proje ve frontend/build eşitliği bağımsız bağlandı;
eski testler yeni koşu diye sayılmadı. Kaynak inceleme kaydı 166 eski + 2 bağımsız
receipt = 168; eski başarısız koşular ayrı ve değişmeden korunur.

Yeni sahipli genuine ortamında giriş/servisler ve 8 fixture + 2 lane / 65 başarılı
HTTP hazırlığı tamamlandı. **Tam register henüz çağrılmadan** qualified fixture
preflight `scripts/oidc-lab-private.ps1:9` Set-Acl adımında exit1 ile durdu.
Özgün OS hata gerekçesi yoktur. Salt okunur inceleme mevcut dizinin doğru sahipli,
korumalı tek-owner FullControl izinlerini doğruladı; izin onarımı yapılmadı.
App/compose, extraction peer ve Clam temizliği PASS; kendi volume'ları korunur.
Tam register/TLS/sonlu S2 gözlemleri bu koşuda **0**, kabul veya PR/merge yok.
Mevcut doğru dizinde yeniden ACL uygulamayı kaldıran creation-only doğrulama
ayrı kaynak dalında hazırlanıyor; eski private laboratuvar tekrar başlatılmaz.

HRO `ec87f19`, CE `845bf55` ve Profil `7b1551e` kurtarma paketleri bağımsız
SOURCE_CLEAR; mevcut native hedefin dışında, yeni yürütmeleri **DEFERRED**.
Profil paketinde ilk edit CAS tabanı, iptal edilebilir gerçek parent discard
izni ve geç receipt sonrası private-view koruması dahil üç kaynak bulgusu giderildi.
Profil 20 UI / 16 wire / 10 API-PG / 2 genuine vaka kaynağıdır; test sonucu değildir.
S2 doğrulama gözlemcisinin geçerli boş Flag probe'u çalıştırılmadan durduruldu;
Known IMO `123` ile gerçek400/no-write gözlemine çevrilen ayrı kaynak bağımsız
SOURCE_CLEAR, yürütmesi0. Sonraki adım: düzeltmeleri normal geçmişle birleştirip
büyük paketin gerekli kontrolleri, taze genuine ve bağımsız QA/CI kapısını kapatmak.

Aşağıdaki tarihlendirilmiş bölümler özgün kontrol noktalarıdır; güncel durum üsttedir.

**13 Kasım — en son native sonucu:** `aedffd3` üzerinde1566/1566bileşen,
244/244suite,lint/tip ve20dosyalık üretim derlemesi PASS; hata/skip/pending/todo/
unhandled0. Repository taraması2782dosyada2db-passwordeşleşmesiyle durdu;
client taraması başlamadı. İki tam kaynak ifadesi bağımsız incelemede rastgele
üretici çağrısı olarak sınıflandırıldı; gerçek runtime parolaları private kalır.
166eski kayıt korunarak2exactreceipt entegrasyonu/provision adımı hazırlanıyor;
taramaPASS/PR/merge/kabul ilan edilmedi. CE10dosyalık845bf55paketi bağımsız
SOURCE_CLEAR;14UI/12adapter/17API-PG/1genuine testkaynağı0yürütme. Profil
unknown/owner/CSRF düzeltmesi sonraki ayrı dalda başladı.

**13 Kasım — son frontend kontrol noktası:** `f4eea04` kontrollü devamında209platformlar arası protokol kimliği geçti;
Linux sahipli konteyner kalıntısı0. Tam bileşen paketi1566vakanın1565
PASS/1FAIL sonucu ile332,539s içinde durdu; pending/todo/unhandled0.
`RegulatoryQualification.test.tsx:44:25` genel IN_FORCE seçicisi güncel kayıt,
seçenek ve geçmiş satırını eşliyordu. Tek test `aedffd3` ile güncel lineage
satırına bağlandı; hash ve disabled/zero-send kontrolleri korunup güçlendirildi,
bağımsız SOURCE_CLEAR. Bu yeni hedefte yürütme henüz0; build/tarama başlamadı.
Önceki başarısızlık korunur; yeni native kapı hazırlanıyor, kabul/PR/merge yok.

**13 Kasım — güncel gerçek doğrulama:** backend `64a8442` Release,
**1067/1067 birim +79/79 gerçek PostgreSQL +846/846 API**, hata/skip0;
**117/117** kritik HTTP/audit kapsamı ve migration-model kontrolü PASS.
Sahipli Clam/S3 konteynerleri ve geçici S3 ortam dosyası kaldırıldı.
Bu sayılar özgün backend hedefinde korunur. Bağımsız inceleme657girdi/8proje
eşitliğiyle `f4eea04` için açık yeniden-kullanım bağını doğruladı; yeni backend
yürütmesi veya raporun yeniden etiketlenmesi değildir.
Frontend `f4eea04` lint/tip kontrolü,1manifest+8gizlilik testi PASS.
Windows Python110PASS/1POSIXskip; lab-runtime Node12PASS/2POSIXskip.
Lane Node18/18gerçek geçti fakat13döngü kaynaklı adı raporlayıcı eşleyemedi:
**capture FAIL**, ürün/test başarısızlığı gözlenmedi. Geçen kanıtlar korunarak
sadece doğrulanamayan/çalışmayan kısımlara ayrı `resume-01` çıktısıyla devam
başladı. Kaynak katalog düzeltmesi bağımsız SOURCE_CLEAR; yeni yürütme sürüyor.
Linux/bileşen/build/tarama/yeni tam genuine ve bağımsız final QA/CI açık;
**canonical kabul20/121iş,103/970SP=%10,62 olarak aynı**, yeni PR/merge yok.
Sonraki HRO14dosyalık `ec87f19` kaynak düzeltmesi bağımsız SOURCE_CLEAR ama
**yürütmesi DEFERRED**; CE komut kurtarması ayrı dalda kodlanıyor. Bu iki yeni
paket mevcut doğrulama hedefine dahil değil.
[Güncel düzeltme ve kapı raporu](phases/FOUNDATION-CORRECTIONS-20261113.md).

**13 Kasım — özgün 0c5f8f3 yazım kontrol noktası (aşağıdaki DEFERRED ifadeleri o anı kaydeder):** gemi seçicisi odağı (`4e44101`),
denetim kaydı94yetki sözleşmesi (`91312c5`), insan izinin tek engel seçicisi
(`5e3d652`) ve sertifika aday yükleme yarışı (`cf4b063`) bağımsız SOURCE_CLEAR.
Denetim ekranı ortak enterprise filtre/form/düğme/sayfalama ve ayrıntı düzenine
taşındı (`cc1463b`, SOURCE_CLEAR). Bu beş alt pakette6yeni bileşen regresyonu
kaynağı var; **yeni yürütmeler DEFERRED**, ölçülmüş görsel kabul yok.
Nitelikli hazırlayıcının13dosyalık `23bd7525` sürümündeki tip-eşitliği bulgusu
`edac5f99` ile düzeltildi, bağımsız SOURCE_CLEAR ve normal receiving merge
`2f6f59a` ile entegre.21gezinme anahtarının15/7iki özgün role dağıtımı ve sınırlı
sentetik offline/Photo-Passport politikaları10dosyalık `d9510f8` commitinde;
bağımsız SOURCE_CLEAR ve11dosyalık normal merge `201280c` tamamlandı. Çelişen crew persona beklentisi için yalnız tek
Ship/6capability erişimli beşinci gerçek test-provider hesabı `98a837c` bağımsız
SOURCE_CLEAR, normal receiving merge `0c5f8f3` içinde;
mevcut dört hesabın kimliği/parolası/yetkileri korunur. Sonraki insan-inceleme
kurtarması ayrı dalda yazılıyor; mevcut paket kapısına dahil değil. İnsan/uzman ve üretim
politika onayı üretilmez. Mevcut paket için kaynak incelemeleri kapandı; temiz
hedef dondurma/son AST ve ardından toplu native/protokol/genuine kapıları sırada.
[Düzeltme raporu](phases/FOUNDATION-CORRECTIONS-20261113.md).

**13 Kasım — gerçek paket sonucu ve devam eden kod:** `235d3ea` gerçek browser
koşusu değişmeyen1800s sınırında durdu: **153/176 tamamlandı,95PASS/58FAIL,
23TAMAMLANMADI**; TLS3/3PASS. Masaüstü88=55PASS/33FAIL; dar ekran65=40PASS/25FAIL,
23tamamlanmadı. Bu sonuç kabul değildir. Sahipli app/compose/peer/Clam kapatıldı;
iki kendi volume'u korundu. Bir süreçsiz geçici profilin silinmesi otomatik onay
incelemesince “blocked by policy” ile reddedildi; ek gerekçe yok, yeniden deneme
veya başka yol kullanılmadı. Cleanup bu profil için BLOCKED.

Günlük kapalı geçmiş ayrıntısının açılması ve gizli veri içermeyen tanı raporu
`faf7f91` üzerinde yazıldı ve bağımsız incelendi: **8/8 gizlilik +1/1 tam manifest
import testi PASS**. Ön yüz/contracts/lock girdileri önceki235d ile aynı;
1527bileşen sonucu yeni koşu diye sayılmadı. Ayrı temiz laboratuvarda14temsilci
vaka tamamlandı:1PASS/13FAIL,TLS3/3PASS; düzeltilen günlük disclosure gerçek geçti.
Yeni laboratuvar profilleri/servisleri0kalıntıyla kapandı; eski blocked profil
korundu. Bu tanı tam176kabulünün yerine geçmez.

S3 qualification işlem kurtarması9dosyalık `afa706e` paketinde yazıldı.
İnceleme iki kaynak hatası buldu: desteklenmeyen16test seçeneği ve geç gelen
dosya okumasının eski editor closure'ı. Düzeltmeler ve4anlamlı regresyon yazıldı;
8QORmaddesi bağımsız kaynak incelemesinde CLEAR. Normalcommit `ef9cb2c`, receiving
`7722114` içinde15dosyalık S3+tanı kodu birleşti; **S3 yeni yürütmeleri DEFERRED**.
[S3 kaynak paketi](phases/S3-QUALIFICATION-OWNER-RECOVERY-20261113.md). Üç kurgu kural/altı
typed witness'ı normalAPI/dosya/Clam/ayrı sentetik aktörlerle üretecek hazırlayıcı
`edac5f99` üzerinde bağımsız SOURCE_CLEAR ve receiving `2f6f59a` içinde entegre;
gerçek hazırlayıcı yürütmesi DEFERRED. VERIFIED seed veya gerçek insan/operasyon
onayı üretmez.

Özgün68fb45c Release/**1067birim/837API/117kritik** PASS,235d **1527bileşen**,
lint/typecheck/build ve2750kaynak/20istemci0bulgu kanıtı kendi kapsamında korunur.
Geliştirme bağımlılıklarında tek danışmaya bağlı10moderate bulgu açık;
production omit-dev0bulgu, muafiyet yok. Resmî kabul **20/121iş,103/970SP=%10,62;
0/196ayrı ekran**; yeni PR/push/merge yok. [Paket raporu](phases/BUNDLE-PORT-ISOLATION-20261113.md).

**13 Kasım — S8 teknik komut ve 17 dil paketi:** ön yüzün **1524/1524 bileşen
testi**, lint, tip kontrolü ve üretim derlemesi geçti. Backend Release derlemesi,
**1007/1007 birim testi** ve **79/79 gerçek PostgreSQL entegrasyon testi** geçti.
Bu yürütmeler `5e17850` kapsamındadır; test verisindeki sabit istemci değerini
kaldıran `8a9462d` için değişmeyen girdiler açık kaynak bağıyla korunur.
Son değişikliğin 8/8 Python testi de geçti; önceki 56 Python testine ek sayılmaz.

API entegrasyonu **837/837 PASS**, hata/skip 0; gerçek kritik HTTP/yazma
kapsamı **117/117**. İlk girişimin Windows komut sınırı teşhis edilip dört shard
ile bütün vaka kapsamı korundu; özgün başarısız kayıt silinmedi. Kaynak taramasındaki bir
test-verisi bulgusu düzeltildi; yeni taramalar 2736 kaynak ve 20 istemci
dosyasında sıfır bulguyla geçti. İmzalı fixture henüz uygulanmadı; gerçek browser,
bağımsız son hedef QA ve yeni CI kapıları açık. Açık önizlemeye dokunmadan ikinci
laboratuvarı çalıştırmak için ayrı port izolasyonu görevi başlatıldı. Yeni PR/push/merge yok.
Resmî kabul **20/121 iş, 103/970 SP = %10,62; 0/196 ayrı ekran** olarak aynı.
[Güncel büyük paket raporu](phases/OBSERVATION-SIGNED-FIXTURE-20261112.md).


**12 Kasım — S8/PMS gözlem komutları:** 401/403 sonrası belirsiz capture/revoke
komutunu koruma, asıl kullanıcıyla güncel CSRF üzerinden açık retry, private
DOM/üst ekran erişim çekilmesi ve işlem sürerken navigasyon koruması yazıldı.
Yeni UI/adapter,6API/PG vakası ve1gerçek-host browser senaryosu kaynakta mevcut;
**bütün yeni yürütmeler DEFERRED**. Gerçek gözlem source/yetki fixture'ı ve toplu
kapılar açık; resmî kabul artmadı. [Güncel teknik rapor](phases/MAINTENANCE-OBSERVATION-RECOVERY-20261112.md).


**Analizden yeni geliştirme:** DEV-052/053 ekipman/bakım temeli içinde asıl
kullanıcıya bağlı taslak ve belirsiz komut kurtarması yazıldı: güncel oturum/yetki
kontrolü, aynı anahtar/gövdeyle açık retry, kayıt kimliğinin URL'de korunması ve
gözlem formunun taslağı kaybetmeden askıya alınması. Yeni UI/API/PG/browser test
kaynakları yazıldı; **yürütme kendi teknik paket kapısına ertelendi**.
[Teknik ilerleme raporu](phases/TECHNICAL-COMMAND-OWNER-RECOVERY-20261111.md).
Tam gözlem komut kurtarması ve canonical teknik kapsam açıktır; resmî yüzde artmadı.


**Tahmini termin:** mevcut paket/PR hazırlığı **20 Kasım 2026**; uçtan uca gemi+römorkör MVP **26 Şubat 2027**; dört haftalık gerçek pilot ve teslim hazırlığı **30 Nisan 2027**. Bunlar sabit kapsam, düzenli kapasite ve zamanında uzman/pilot erişimi varsayan planlama hedefleridir; ölçülmüş SP hızına dayalı kesin taahhüt değildir. Resmî kabul **20/121 iş ve 103/970 SP = %10,62**; kalan 101 iş/867 SP, yazılmamış kod yüzdesi değildir. [Durum ve takvim raporu](phases/DELIVERY-FORECAST-20261111.md).


Güncel yerelleştirme kaynak kontrol noktası `23b87d4`: **17/17 tam ana katalog**, 17 ortak katalog ve **17 × 139 sunum etiketi** yazıldı ve aynı dala entegre edildi. Her ana katalog 3169 metin alanı kapsar. Arapça RTL yerleşimi, ortak düğmeler ve source code/değer koruması uyarlandı. Bağımsız statik incelemede bulunan NONE/eksik-beyan metin ayrımı `3c30144` ile düzeltildi ve kaynak düzeyinde tekrar incelendi.

**11 Kasım PR hazırlığı:** `23b87d4` ön yüz alt kapısı geçti: lint, tip kontrolü, 3/3 yeni form testi, **1437/1437 tam bileşen testi** ve üretim derlemesi. Hata/skip/pending/todo/unhandled0. Gerçek browser/signed, bütünleşik bağımsız QA ve CI kapıları açık. Önceki 1430/1435 sonucu ve beş düzeltmenin 36/36 dar doğrulaması kendi hedeflerinde korunur. Teknik komutların asıl kullanıcıya bağlanması ayrı geliştirme dalında başladı; bu yeni paketin testleri kendi teslim kapısına ertelendi. 17 katalog dosyasının yazılması, bütün ekranların runtime doğrulaması veya sprint kabulü değildir. Yeni kod canlı önizlemeye derlenmedi; yeni PR açılmadı. Sonraki adım bu paketin PR hazırlığındaki toplu yürütme, bağımsız son hedef QA ve required CI'dır.

Ayrı [PR16](https://github.com/kadirvurgun/Poseidon/pull/16) hedefi `32ff1d0` için iki CI koşusunda dört zorunlu iş de geçti: her olayda API 826/826 integration, 176/176 unit, hata/skip 0 ve 117/117 kritik işlem. Önceki tam signed sonuç 15 PASS / 159 FAIL olarak korunur; güncel tam signed ve bağımsız son QA olmadan merge yoktur. Canonical kabul **103/970 SP (%10,62)** olarak değişmedi.

[11.11 yerelleştirme raporu](phases/LOCALIZATION-17-20261109.md) · [Görev ve kabul koşulları](tasks/LOCALIZATION-17-01.md)

Yerelleştirme güncel foundation kaynaklarıyla yerel dalda birleştirildi; bu yeni hedefin toplu ön yüz kontrolleri yürütülüyor, bütün paket henüz kabul edilmedi. Aşağıdaki sonuçlar belirtilen özgün commit kapsamlarıyla korunur.


[PR16](https://github.com/kadirvurgun/Poseidon/pull/16) taslak olarak açık. `32ff1d0` hedefinin push ve PR koşularında dört zorunlu CI işi de geçti. Her iki artifact gerçek API için **826/826 integration, 176/176 unit, hata 0, skip 0; 117/117 kritik işlem** gösteriyor. Tam imzalı 174 senaryonun önceki gerçek sonucu **15 PASS / 159 FAIL**; güncel kaynak üzerinde tekrar koşulmadı. Güncel bağımsız son hedef QA ve tam signed kapı açık olduğundan merge yapılmadı.

Canonical kabul **103/970SP=%10,62;20/121iş;0/196ayrı ekran**. S0/S1 kabulü korunur; S6 seçili9iş/87SP ve S8 seçili2iş/26SP tamamlanmış faz değildir.

| Kontrol | Gerçek sonuç ve sınırı |
|---|---|
| Domain / Persistence | Önceki aynı kaynak alt ağaçlarında756unit,75persistenceunit,79gerçekPG;0skip. |
| API / client | Önceki176APIunit;1337component ve72ordinary gerçek API browser. İlk tamCI816/822; altı hata korunur. |
| CI16 düzeltmeleri | İki gerçek transaction receipt yarışı önce409 ile yeniden üretildi; düzeltme sonrası9/9PG. Kaynak revizyonu/immutable dosya/gerçek OpenAPI düzeltmeleri5/5PG. Entegre generatedconsumer typecheck geçti. |
| Lifecycle | Author31Linux/24Windows; bağımsızLinux7/7,0skip. QA-GATE-004 kapandı. Yalnız sahipli SID/process tree temizlenir; kanıtlanamayan cleanup provider’ı korur. |
| Repo scan |6abbe829 kaynak ve çalışma metadata girdilerinde2643dosya,0bulgu,93,689s. Önceki başarısız/kesilen kanıtlar silinmedi. |
| Tam kabul | Yeni tamCI, genuine signed manifest ve bağımsız final-target kabulü bekleniyor. Önceki native kesilmeler PASS sayılmaz. |

İstenen kadirvurgun test hesabı yeni disposable provider’da oluşturuldu. Gerçek strict-TLS browser login, secureHttpOnly cookie, kendi tenant erişimi ve foreign404 doğrulandı; parola kaynakta/dosyada tutulmadı, eski hesaplar ve private generation zinciri korundu. Önizleme açık; runtime build/config yeni hedefe taşındığında signed kanıt ayrıca alınacak.

Kullanıcının yeni talimatıyla geliştirme önceliği17dilli JSON i18n. Ayrı ürün dalında ortak17×38çeviri, kalıcı locale, ArapçaRTL, erişilebilir seçici ve test kaynakları yazıldı.3169ürün metni/2991benzersiz değerin EN/TR kataloğu donduruldu; AI çeviriler devam ediyor. Bu yeni paket PR16’ya dahil değil; testleri büyük paket kapısına ertelendi ve PASS ilan edilmedi. Dil değişimi canonical kodları, taslakları, actor/tenant veya idempotency içeriğini değiştirmemeli.

[Ayrıntılı PR kapısı](phases/BUNDLE-PR-GATE-20261109.md) · [Canonical kayıt](project-status.json)


09.11.2026 sonraki kapı:317704f hem push42653576164 hem PR42653615048 için4/4CI işi yeşil; API826/826integration ve176/176unit,0skip. Tam kaynak değişimi olmayan eski kapsam kanıtları kendi checkpoint’inde korunur.69bc92c fixture tamamlama kodunda4Pythoncrew+18Pythonplan+13Nodejournal/history kontrolü geçti;2650dosya taramasında0bulgu. Dört gerçek hesap/yediAPIverigrubu ve son legacy önkoşulları tamamlandı.174senaryolu desktop/narrow genuine signed koşusu başladı; başarısız vakalar var, tamamı PASS veya merge kabulü yok. Yeni sourceCI/bağımsız finalQA ve gerçek signed sonuçları açık.

Ayrı i18n ürün dalında10tamkatalog ve17ortak katalog yazıldı;3169metin alanı. UI/RTL/taslak-koruma testleri yazıldı, yeni paketin yürütmesi DEFERRED. Tamamlanmayan diller İngilizce kopyalarıyla doldurulmadı.


11.11güncellemesi: gerçek174signedmanifesti69bc92c üzerinde15PASS/159FAIL ile tamamlandı; kabul edilmedi.8e0523d’de API826/826+176/176ve117/117kritikişlem geçti, ancak GitHub’ın kendiInternalservererror hatası diğer requiredjobları oluşturmamış.0fb4bee her vaka için gerçek taze giriş ve güvenli derin-hedef navigasyonu ekler;36darprotokol testi+2gerçekOIDCgiriş geçti,2652dosya taramasında0bulgu. Yeni tam signed/CI/bağımsızQA açık; PR16merge edilmedi. [Güncel kapı raporu](phases/BUNDLE-SIGNED-RECOVERY-20261111.md).


11.11 güncel kaynak: `32ff1d0` için [PR CI](https://github.com/kadirvurgun/Poseidon/actions/runs/42911168567) ve [push CI](https://github.com/kadirvurgun/Poseidon/actions/runs/42911160703) başarılı. Önceki GitHub internal-server-error ve 174 signed başarısızlık kayıtları korunur. Ayrı yerelleştirme dalında 11 tam ana katalog, 17 ortak katalog ve 17 × 81 sunum etiketi yazıldı. Altı ana katalog ve yeni paket doğrulaması açık; yeni test yürütmesi DEFERRED.
