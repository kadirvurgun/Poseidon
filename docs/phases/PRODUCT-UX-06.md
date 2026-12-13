# PRODUCT-UX-06: MD-01/02 bağımsız QA düzeltmeleri, pasif gemi engeli (B1) ve RAD-015 mevzuat yaşam döngüsü (13.12.2026)

**Kaynaklar**
- `docs/analysis/product-ux-gap-20261211.md` §2.2 (silme ve pasife alma kuralı)
- `docs/requirements/po-rad-20261210.md` (RAD-015 ve "Doğrulanmamış bilgiler")
- `docs/analysis/rad-015-gap-20261213.md`

Dal: `feature/product-ux-20261211`.

**İşi kim yaptı**
- Bağımsız QA ve RAD-015 boşluk analizi: alt-ajanlar. Her ikisi de salt okunurdu; QA'nın yazarı ile inceleyicisi farklı kişilerdi.
- B1: alt-ajan, dal `worktree-agent-a0f980f0a37f26950`.
- RAD-015: alt-ajan, dal `worktree-agent-abe27c3957c165fb3`.
- B2, B3, B5, B6 düzeltmeleri, birleştirme ve doğrulama: koordinatör.

**Durum: yerelde doğrulanmış alt paket, PUSH EDİLMEDİ.** Kimlik taban dalının CI'ı kırmızı. CI, PostgreSQL testleri ve RAD-015/B1 için bağımsız QA bekleniyor.

## Teslim edilen davranış

### MD-01/02 bağımsız QA (inceleme yapılan HEAD: 8360ad11)
Kiracı izolasyonu, denetimli yazma yolu, eşzamanlılık ve idempotency kontrollerinde sorun bulunmadı. Bulgular:

| Bulgu | Açıklama | Sonuç |
|---|---|---|
| B1 | Pasif gemi operasyonda hâlâ aktifti | Düzeltildi (aşağıda) |
| B2 | Sınıflandırma formu yanlış yetkiyle açılıyordu | 6b8ddadf: form yalnız `canManage` ile açılır. Regresyon testi düzeltme olmadan kırmızı, düzeltmeyle yeşil |
| B3 | Durum komutunda exact-action ve commit öncesi yeniden kontrol yoktu | 6b8ddadf: `PUT /vessels/{id}` ile aynı desen eklendi |
| B4 | Pasife alınan tanım aynı anda atanabiliyor | **Kabul edilen yarış.** Kilit için ham SQL gerekir; AGENTS.md bunu kısıtlar. Etkisi pasif bir tanıma atamadan ibaret, veri kaybı yok |
| B5 | Türkçe i/İ/ı aramayı bozuyordu | 0b52c9d9: `SearchFold` hem bellek içinde hem SQL'de uygulanır |
| B6 | Sınıflandırma seçenekleri ilk 100 kayıtla sınırlıydı ve hata sessizce yutuluyordu | 38477110: seçenekler sayfa sayfa okunur, hata görünür, mevcut atama seçili kalır |

### B1: pasif gemi yeni operasyonel kayıt almaz (d4b6da03, 8fc0cdab, 37655c0e)
- **Sunucu tarafı engel:** `RetiredVesselGuard` denetimli SaveChanges yolunda çalışır, bu yüzden web, çevrimdışı tekrar oynatma ve içe aktarma yollarının hepsini kapsar. Aktif olmayan gemide yeni bir kök kayıt açılmak istenirse 409 `vessel_retired` döner ve bir güvenlik olayı yazılır.
- **Kapsanan kayıt türleri (14):** iş izni, risk, kusur, iş emri, bakım işi ve planı, ekip ataması, günlükler, römorkör günlüğü ve işi, duruş, sefer, vardiya devri, yük.
- **Engellenmeyenler:** mevcut kayıtların güncellenmesi ve kapatılması, alt satırlar, okuma.
- **Yeniden aktifleştirme** engeli kaldırır.
- **Koordinatör kararı (ISM Code 9):** emniyet olayı ve siber olay bildirimi pasif gemide de açık kalır, çünkü satıştan önce yaşanan bir olay satıştan sonra bildirilebilir. Emniyet olayları grid'i "Yeni" düğmesinde pasif gemiyi de sunar.
- **Sözleşme:** `VesselDto` ve `OperationVesselDto` nesnelerine `status` alanı eklendi; ilgili tüm çözücüler bu alanı zorunlu tutar.
- **Arayüz:**
  - Seçiciler ve grid'ler pasif gemiyi "(Pasif)" diye işaretler.
  - "Yeni" düğmesi yalnız aktif ve yazılabilir gemileri sunar.
  - Araç değiştirici pasif gemiyi seçilebilir bırakır, böylece geçmiş kayıtları okunabilir.
  - `vessel_retired` hata metni 17 dilde var.
- **Kapsanmayan kayıt türleri:** MOC, sertifikalar, dokümanlar, ekipman, yedek parça talepleri, servis raporları, drydock, İK atamaları ve diğerleri. Kapsamak için türü `GuardedRoots` listesine eklemek yeterli.
- **Ek düzeltme:** MD-04'ten kalan eksik `transition_not_allowed` hata metni 17 dile eklendi.

### RAD-015: mevzuat yaşam döngüsü (17069ca7, 3b5afa61)
- **Sıra:** DRAFT → IN_REVIEW → IN_PRINCIPLE (Prensipte onay) → ADOPTED → [AWAITING] → FUTURE_EFFECTIVE → IN_FORCE.
  - SUPERSEDED yalnız IN_FORCE'tan sonra gelebilir.
  - DRAFT'a dönüş her zaman serbesttir.
- **Geçiş kuralları:**
  - Tek seferde yalnız bir adım ilerlenebilir.
  - Her adımı bir önceki adımı yapan kişiden farklı biri yapar.
  - DRAFT dışındaki her geçiş bir kaynak locator'ı ve not ister. Bu kanıt yeni `EvidenceJson` kolonunda saklanır ve olay hash'ine dahildir.
  - ADOPTED ve sonraki durumlar PRIMARY bir kaynak ister. Bu kural yalnız geçiş anında uygulanır, mevcut kayıtlar geçerli kalır.
  - MEPC 85 gibi doğrulanmamış maddeler en fazla "Prensipte onay" durumuna ilerleyebilir.
- **Migration:** `20261212235059_Rad015RegulatoryLifecycle`. CHECK kısıtına `IN_PRINCIPLE` eklendi, ayrıca `EvidenceJson` kolonu eklendi.
- **Zorunlu kontrol:** yalnız IN_FORCE durumundaki kural zorunlu kontrol üretir. Önizlemede DRAFT ve IN_PRINCIPLE `NOT_CURRENT` sayılır.
- **Arayüz:**
  - Durum serbestçe seçilmez; "Sonraki adım" düğmeleri kullanılır.
  - Beş Türkçe etiket gösterilir.
  - Kanıt alanları zorunludur.
  - Birincil kaynak düzenleyicisi ve uyarılar eklendi.
  - 17 dil ve TR/EN yardım güncellendi.

## Doğrulama (birleşik dal, gerçek sonuçlar)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 uyarı / 0 hata |
| `has-pending-model-changes --context PoseidonDbContext` | değişiklik yok |
| Domain (tam proje) | 2507/2507 |
| Persistence `RegulatoryLifecycleStorage` + `MigrationIdOrdering` + `RetiredVesselGuard` | 16/16 |
| API `EndpointProfileRegistry`, `SourceReview`, `S1AuditedWriteArchitecture`, `WorkspaceMenuLabel`, `ApiSecurityAuditLiteralCode` | 10/10 |
| `test_endpoint_profiles.py`, `test_s1_audit_contract.py`, `test_i18n_untranslated.py` | OK / OK / OK |
| OpenAPI ve `api.d.ts` birleşik dalda yeniden üretildi | fark yok |
| `tsc --noEmit` | temiz |
| Hedefli vitest (i18n, help, menü, Regulatory*, VesselRetired, VesselRegistry, switcher, SetupChecklist, Analytics, code-label-backend) | 27 dosya, 1413/1413 |
| Tam vitest | 342 dosya, 4914/4924. 9 hata yalnız `scripts/offline-shell-build.test.ts` (bilinen yerel Node 22 SubtleCrypto farkı, CI Node 26). 1 hata `code-option-labels` yük altında; tek başına 8/8 |
| PG entegrasyon testleri: `RetiredVesselGuardTests` (API), `RegulatoryLifecycleRad015Tests`, `SetupChecklist`, `Catalog_name_search…`, güncellenen niteleme yardımcıları | AUTHORED, **DEFERRED** (`docker info` yanıt vermedi) |
| Lab node birim testleri (`register-manifest` vb.) | Yerelde Node 22 + Windows ortamında 11 hata var. Lab dizini değişmedi; hatalar ortamdan kaynaklanıyor. CI'da Node 26 ile koşar |

## Açık kalanlar
- **Lab tarayıcı yolculukları** (`scripts/bundle_qualified_fixture_provision.ts`, `bundle_fixture_legacy_finish.ts`, `register-specs/regulatory-admission-cases.ts`) yeni zinciri tamamlayamaz. Zincir üç ayrı kişi ister (taslak yazarı, inceleyici, bağımsız üçüncü kişi), lab'da ise yalnız iki kimlik var. Üçüncü bir sentetik lab niteleyici kimliği gerekir. Bu yolculuklar CI'da koşmuyor.
- **Davranış değişikliği:** kural taslağı simülasyonu artık her zaman `NOT_CURRENT` gösterir. Bu planın gereğidir.
- **Uzman (SME) gözden geçirmesi:** birincil kaynağı olmayan mevcut ADOPTED ve sonrası kayıtlar Regulatory SME tarafından gözden geçirilmeli. Bu oturum o gözden geçirmeyi yapmadı ve imzalamadı.
- **B1 sınırlamaları:**
  - Çevrimdışı yakalanıp pasife almadan sonra senkronlanan kayıt, öğe bazında sonuç yerine düz 409 alır.
  - Pasife alma ile aynı anda yapılan bir oluşturma engelden geçebilir; durum okuması kilit almaz.
- **Test boşlukları:** başka kiracının id'si ile status/classification çağrısında 404; gemi bazlı okuyucu kapsamı; commit öncesi yetki geri alma (B3) için PG testi.
- **MD-01 kapsam açığı:** MMSI, çağrı işareti, NT/DWT, inşa yılı, bağlama limanı, çekme gücü, IMO kontrol basamağı ve RAD-006 kimlik geçmişi teslim edilmedi.

## Bağımsız QA (B1 + RAD-015, HEAD a9f37256) ve düzeltmeler — commit 5becadef
| # | Bulgu | Karar |
|---|---|---|
| 1 (orta) | Kabul edilmiş (ADOPTED ve sonrası) bir kuralı DRAFT'a geri çekmek ikinci kişi ve kanıt istemiyordu. Bu geri çekme zorunlu kontrolleri anında kaldırır | **Düzeltildi.** `WithdrawsAdmission` eklendi. ADOPTED/AWAITING/FUTURE_EFFECTIVE/IN_FORCE→DRAFT için ikinci kişi ve kanıt zorunlu. Diğer durumlardan düzeltme serbest kaldı. İstemcide aynı kural `withdrawsAdmission` ile uygulanıyor |
| 2 | Sesli olay taslakları bir olay raporu türü; pasif gemide de açılabilmeli | **Düzeltildi.** `VoiceEventDraftWorkspace` ızgarası `allowRetiredForNew` alıyor |
| 3 | Sentetik seed fikstürleri pasif gemiye kayıt yazmaya çalışırsa `RetiredVesselGuard`'a takılır | **Düzeltildi.** `RetiredVesselGuard.WithoutRetiredVesselsAsync` aktif olmayan gemileri fikstür girdisinden çıkarır. `DemoFixtureCommand` ve `SeedImporter` (Tug/Technical/Crew/Hr) bunu kullanır |
| 4 | Tasarım notu | Kayıt altına alındı, kod değişikliği yok |

Doğrulama (gerçek): build 0/0; Domain `RegulatoryQualificationPolicyTests` 18/18; Persistence `RetiredVesselGuardTests` ve `*FixtureTests` 34/34; `tsc` temiz; vitest Regulatory*/VesselRetired/VoiceEventDraft/qualification 66/66; `qualification-api.test.ts` 7/7.
