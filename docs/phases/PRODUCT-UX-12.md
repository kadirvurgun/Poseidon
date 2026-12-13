# PRODUCT-UX-12 — OFF-03 sertifika ve OFF-04 kontrollü doküman çevrimdışı okuma kopyaları (RAD-001-AC4, AC7)

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri yazıldı, **DEFERRED** (Docker yok). Bağımsız QA bekliyor. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC4/AC7; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-03, OFF-04.

Commit'ler:
- OFF-04: alt-ajan, 8ad0bb3f + 5f2f5dfe, birleştirme 0b76bea7.
- OFF-03: alt-ajan, 9ac8cec6 + a5bb3691, birleştirme 9d134d4c.
- Koordinatör düzeltmesi: 136ef122.

## OFF-03 — Crew sertifika sorgusu (AC4)
- **Uç:** `GET /api/v1/vessels/{vessel}/crew-certificate-offline/snapshot` (NATIVE-READ-1, `no-store`).
  - Yetki çevrimiçi tekil sertifika okumasıyla aynıdır (`crew.read` + `crew.certificate.read` + `crew.identity.read`). Kiracı ve gemi kapsamı sunucuda denetlenir. Sorgu parametresi gelirse 400 döner.
  - Her okuma `CredentialOfflineSnapshotRead` güvenlik denetim olayı yazar.
- **Kopyanın içeriği:**
  - Yalnız süresi bitmemiş atamalar alınır.
  - Doğrulama durumu saklandığı gibi döner. UNKNOWN ve PENDING_VERIFICATION asla "geçerli" görünmez.
  - Sağlık sertifikaları dışlanır ve `excludedHealthCount` ile sayılır.
  - Kişisel alanlar `CrewCertificateOfflineSnapshotPolicy` ile dışlanır.
  - En fazla 200 kalem; sınır aşılırsa `truncated`.
  - Süre: `snapshotAt` + 24 saat.
- **İstemci:**
  - Kopya ayrı şifreli IndexedDB deposunda (`poseidon.offline.read-snapshot.v1`) tutulur; cihaz dışına çıkarılamayan AES-GCM anahtarı kullanılır.
  - Kopya sekmeye kiracı ve kullanıcı özetiyle bağlıdır.
  - `/app/crew-certificates/{gemi}` ekranında "Çevrimdışı kopyayı güncelle" düğmesi var. Çevrimdışıyken ya da ağ hatasında ekran kopyayı salt okunur gösterir, yanında `OfflineSyncStrip` ve "Son senkron" bandı bulunur.
  - Süresi dolmuş kopya veya şüpheli cihaz saati "süresi doldu, doğrulanmamış" olarak gösterilir.
  - Çevrimdışında atama ya da uygunluk kararı verilemez.
- **Koordinatör kararı (136ef122):** sertifika numaraları kopyadan çıkarıldı.
  - Çevrimiçi kayıt numarayı bilerek yalnız tekil ve denetimli okumada gösterir. Toplu cihaz kopyası bu korumayı aşardı.
  - Politika sürümü v2 oldu; v1 kopyalar reddedilir.
  - Numara ancak §7.4 gizlilik/hukuk kararıyla geri eklenebilir.

## OFF-04 — Kontrollü doküman (AC7)
- **Uç:** `GET /api/v1/vessels/{vessel}/controlled-documents/offline-snapshot` (NATIVE-READ-1, `no-store`, `file.read`). ISPS dokümanları yalnız `document.isps.read` yetkisiyle görünür.
- **Seçim:** yalnız yürürlükteki (EFFECTIVE + RELEASED, yayım zamanı geçmiş, dokümanı elden çıkarılmamış) revizyonlar alınır. Kural `ControlledDocumentOfflineSnapshotPolicy` içindedir.
- **Kota:** 50 kalem ve 32 MiB. Sınırı aşanlar `omittedCount` ile sayılır ya da `OVER_QUOTA` olarak işaretlenir; hiçbiri sessizce düşmez.
- **Süre:** 36 saat.
- **Dosya baytları:** yalnız mevcut güvenli yol kullanılır (`content-access` DOWNLOAD + `files/{id}/bytes`). SHA-256 hem saklamadan önce hem her açılışta doğrulanır.
- **Ekran:** `/app/document-compare/{gemi}` içinde doküman rafı bulunur.
  - Bant: "Revizyon X · senkron: <sunucu saati>".
  - Ayrıca gösterilenler: süresi doldu, saat şüpheli, "güncel değil" (sunucuda daha yeni revizyon var), geri çekildi, kısıtlı, kota ve bütünlük hatası.
- **Service worker:** `scopedRoutes` listesine `/app/document-compare/{gemi}[?document]` eklendi.

## Varsayımlar ve insan kararı bekleyenler
- **Kopya süreleri:** sertifika 24 saat, doküman 36 saat (§7.2).
- **Sertifika kopyasının alan listesi (§7.4):** sağlık eşleşmesi temkinli yapılır. Adında sağlık kelimesi geçen eğitim sertifikaları da dışlanır (ör. "Medical First Aid").
- **Kapalı sekme veya yeniden başlatma:** kopya çevrimdışında açılmaz; önce çevrimiçi giriş gerekir. Bu §7.3 kararına kadar kapalı başarısızlık davranışıdır.
- **Doküman senkronu ek yetki ister:** `content-access` için yazma atfı gerekir ve her indirme denetimli bir DOWNLOAD kaydı oluşturur.
- **Eski `DocumentDraft` dokümanları kapsam dışıdır.**

## Doğrulama (birleşik dal, gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata / 0 uyarı |
| Domain (tam, birleştirme sonrası) | 2639/2639 |
| Domain `CrewCertificateOfflineSnapshotPolicyTests` (136ef122 sonrası) | 29/29 |
| API (Integration dışı, tam) | 768/768 |
| API `CrewCertificateOfflineContractTests` + `EndpointProfileRegistryTests` (136ef122 sonrası) | 6/6 |
| Persistence `ApiSecurityAuditLiteralCode` + `MigrationIdOrdering` | 12/12 |
| `test_endpoint_profiles`, `test_s1_audit_contract` | OK |
| OpenAPI (946 yol) ve `api.d.ts` yeniden üretimi | birleştirme sonrası fark yok; 136ef122'de yalnız `certificateNumber` çıktı |
| `tsc -b` | 0 |
| `eslint .` | 0 |
| i18n | 15 dilde missingKeys 0 / extraKeys 0 |
| vitest sertifika (136ef122 sonrası) | 29/29 |
| vitest tam | bkz. handoff |
| PG `CrewCertificateOfflineSnapshotTests`, `ControlledDocumentOfflineSnapshotTests` | **DEFERRED** |
| Playwright çevrimdışı açma | **DEFERRED** (OFF-10) |
