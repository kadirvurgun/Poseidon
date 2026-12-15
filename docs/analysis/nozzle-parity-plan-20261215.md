# Nozzle paritesi: güncel boşluk ve iş planı (15.12.2026)

Talep (kullanıcı, 15.12.2026): "Nozzle Rakip Analizi" raporundaki, rakipte olup bizde olmayan **tüm maddeler** POSEIDON'da olacak. Eksik bilgi webden araştırılacak.
Kaynaklar: rapor (27.11.2026), `docs/analysis/nozzle-research-20261215.md` (kamuya açık sayfalar + mevzuat), kod envanteri @ e4fda61e.
Dal: `feature/nozzle-parity-20261215`. Menü yapısı `feature/product-ux-20261211` dalında değişiyor; menü girişleri o dal birleşince eklenir.

## Kapsam kararı
03.02 ve 05.01 finans, bordro, satın alma ve tedarikçi portalını kapsam dışı tutuyordu. Kullanıcının 15.12.2026 talebi bu kararı **değiştirir**: dördü de kapsam içidir. Önceki belgeler değişmez kayıt olarak kalır.
Değişmeyenler: emniyet kararı insandadır; UNKNOWN hazır sayılmaz; kiracı izolasyonu; görev ayrılığı; denetlenmiş SaveChanges. Eksik yöntem/oran/eşik, ikinci kişinin onayladığı sürümlü şirket ayarı olur; koda gömülü ulusal vergi/SGK oranı yoktur.

## Madde durumu ve paketler
| # | Madde | Kodda bugün | Paket | Dalga |
|---|---|---|---|---|
| 1 | Sertifika süre bildirimi (e-posta/push) | Motor yalnız bakım planı okur; e-posta yalnız davet/kimlik | NP-03 | 1 |
| 2 | Tatbikat ve eğitim | Tatbikat var; hatırlatma yok; kalkış hazırlığı sabit UNKNOWN | NP-01, NP-03 | 1 |
| 3 | Çalışma/dinlenme saatleri | Var; dinlenme bölünmesi, aylık çizelge ve imza yok | NP-04 | 2 |
| 4 | MOC | Var; geçici değişiklik süre hatırlatması yok | NP-03 | 1 |
| 5 | MARPOL kayıtları | Defterler var; EPI, tank bakiyesi yok | NP-05 | 2 |
| 6 | Rotasyon / self-servis portal | Rotasyon var; kendi profil/sertifika yüklemesi yok | NP-06 | 2 |
| 7 | Mobil | Çevrimdışı kabuk var; kurulabilir PWA, kamera, push yok | NP-07 | 2 |
| 8 | ERP bağlayıcıları | Genel motor var; SAP/Dynamics/Logo yok | NP-08 | 3 |
| 9 | Hazır risk matrisi | Kiracı matrisi var; başlangıç şablonu yok | NP-09 | 2 |
| 10 | Enerji ve emisyon | Yalnız uygulanabilirlik | NP-05 | 2 |
| 11 | BI / rapor oluşturucu | Tasarımcı var; 3 veri kümesi, zamanlayıcı ve e-posta yok | NP-10 | 3 |
| 12 | Kaptan gözden geçirmesi | Yok | NP-11 | 2 |
| 13 | Ekip performans değerlendirmesi | Yok | NP-11 | 2 |
| 14a | Satın alma, stok | Yalnız kritik yedek + teknik talep | NP-12 | 1 |
| 14b | Finans + tedarikçi portalı | Yok | NP-13 | 2 |
| 14c | Bordro ve ekip masrafı | Yok | NP-14 | 3 |
| 15 | Hava durumu kaynağı (römorkör GO) | Sabit UNKNOWN | NP-02 | 1 |
| 16 | Açık API, AIS/harita | Yok | NP-08, NP-15 | 3 |
| 17 | ISO 27001, PMS tip onayı | Yol haritası | Kod değil: dış denetim ve insan onayı gerekir | - |

## Kabul ölçütleri
- **NP-01** `emergency` kontrolü onaylı rol listesi + şirket aralığı + gözden geçirilmiş son tatbikat + açık kritik bulguyu okur. Aralık yok veya kaynak okunamıyor → UNKNOWN; gecikmiş/hiç yapılmamış/açık kritik bulgu → FAIL; tümü güncel → PASS. RELEASE kararı yine yalnız Kaptanındır.
- **NP-02** Gemi/iş bazlı hava tahmini/gözlemi (kaynak adı, yayın zamanı, geçerlilik penceresi, rüzgâr, dalga, görüş, akıntı) ve onaylı, sürümlü şirket limiti. Pencerenin tamamı kapsanmıyorsa, kayıt eskiyse veya limit yoksa UNKNOWN; limit aşımı FAIL; tam kapsama PASS. GO yine yalnız atanmış Römorkör Kaptanınındır.
- **NP-03** Gemi ve personel sertifikası, tatbikat, eğitim, geçici MOC için eşik bildirimi (varsayılan öneri 90/60/30 gün, şirket değiştirir); uygulama içi + iş e-postası outbox'ı; alıcı rolü, eskalasyon, kişi kanal tercihi; aynı eşik bir kez bildirilir; SMTP yoksa `NOT_CONFIGURED`.
- **NP-04** MLC Std A2.3 / STCW A-VIII/1: 10/24, 77/168, dinlenme en fazla iki parça (biri ≥6 saat), dinlenmeler arası ≤14 saat; onaylı istisna; aylık kayıt formu, denizci ve kaptan imzası, dışa aktarma.
- **NP-05** Çamur/atık denge ve EPI; CII (MEPC.352/353/354/400), EEOI, AB ETS, FuelEU; faktörler kaynaklı ve sürümlü ayar; eksik veri toplamı UNKNOWN yapar, sıfır göstermez; römorkör CII tipi değildir.
- **NP-06** Hesap-kişi bağı; kişi yalnız kendi profilini görür, sertifika taslağı yükler; yetkili kişi inceler.
- **NP-07** Kurulabilir PWA, kamera ile kanıt fotoğrafı, mobil onay kutusu, web push (VAPID yoksa `NOT_CONFIGURED`).
- **NP-08** Connector motoru üstünde SAP, Dynamics 365 BC ve Logo eşleme profilleri; API anahtarı (yalnız özet saklanır, kapsamlı, süreli, iptal edilir), yalnız okuma genel API. Gerçek müşteri sistemi olmadan "doğrulandı" denmez.
- **NP-09** İsteğe bağlı başlangıç şablonları yalnız kiracı TASLAĞINA kopyalanır; ikinci kişi onaylamadan kullanılmaz.
- **NP-10** Kalan standart veri kümeleri, zamanlanmış çalıştırma, e-posta teslimi, grafik; UNKNOWN sıfır olmaz.
- **NP-11** Kaptan SMS gözden geçirmesi (ISM 5.1.5): dönem, bulgular, DPA'ya gönderim, kapanış, yönetim gözden geçirmesine bağ. Değerlendirme: şablon, dönem, puan, denizci görüşü, imza; kendi kendini değerlendirme yok; gizlilik.
- **NP-12** Talep → RFQ → teklif karşılaştırma → sipariş → mal kabul → stok hareketi; depo/konum; tutar limitiyle ikinci kişi onayı; onaylı talebi ve siparişi oluşturan onaylayamaz; stok yalnız hareket defterinden hesaplanır.
- **NP-13** Bütçe (yıl/gider merkezi/dönem), alış ve satış faturası, üçlü eşleşme, çok para birimi (kur kaynağı kayıtlı), ödeme kaydı. Tedarikçi portalı: süreli, tek tedarikçiye kapsamlı, iptal edilebilir bağlantı. Yasal defter değildir.
- **NP-14** Ücret skalası, aylık brüt hesap, avans/kesinti/tahsisat, MLC aylık hesap dökümü, hazırlayan ≠ onaylayan. Ücret verisi ayrı yetkiyle görülür. Vergi/SGK hesaplanmaz; şirketin girdiği kesinti işlenir.
- **NP-15** AIS konumu ve harita: sağlayıcı sözleşmesi ister; sağlayıcı yoksa `NOT_CONFIGURED`, AIS insan kaydının yerine geçmez.

## Doğrulama durumu
Bu belge yazılırken hiçbir NP paketi uygulanmamıştır.
