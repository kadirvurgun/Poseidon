# PRODUCT-UX-22: RAD-005 dijital altyapı ve ağ envanteri (14.12.2026)

Durum: **AUTHORED + yerel hedefli doğrulama**. PG DEFERRED (Docker yok). Bağımsız QA yapılmadı. Push yok.

Kaynak: `docs/requirements/po-rad-20261210.md` RAD-005 → PO belgesi L43–L46 (gemi başı ağ cihazları, sertifika/tip onayı, yazılım sürümü, bağlantı durumu, bakım, siber kontroller); aktif set 07.01 `IND-004` (IACS UR E26, sınıf/inşa tarihine bağlı — mevzuat yükümlülüğü olarak uygulanmadı), 08.02 p79, 63.06 CYP-004.

## Teslim (alt-ajan d66e5276 + f8e8f668, birleştirme 125973b3)
- Yeni modül yok: mevcut CYP-004 siber sistem envanteri (`CyberAsset`) genişletildi — cihaz sınıfı, üretici, model, yazılım sürümü, tip onayı, bağlantı durumu, son kontrol günü. Eski sürümler null = Bilinmiyor. Migration `20261213235645_DigitalAssetInventory`.
- Dokuz inceleme alanından (cihaz sınıfı, BT/OT, kritiklik, üretici, model, yazılım sürümü, tip onayı, bağlantı, son kontrol — QA M1 sonrası) biri eksikse `REVIEW_REQUIRED`; hepsi doluysa `DECLARED_COMPLETE` (yalnız beyan; güvenli/onaylı değil, yeşil gösterilmez).
- `GET /api/v1/cyber-assets` filo listesi (OP-01 kalıbı, gemi isteğe bağlı, kapsam sunucuda); pasif gemide yeni kayıt 409 `vessel_retired` (`RetiredVesselGuard` köküne `CyberAsset` eklendi).
- Web `/app/digital-assets` (Uyum › Siber güvenlik sekmesi): grid, filtreler, Yeni/Görüntüle/Düzenle/Pasife al, durum ekranları; `CyberRecordsPanel` yeni alanları koruyarak gönderir. 17 dil, TR/EN yardım. Sentetik `DigitalAssetFixtures` (--demo-fixtures, hepsi REVIEW_REQUIRED).

## Doğrulama (birleşik dal 125973b3, gerçek)
| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| `has-pending-model-changes` (iki migration birleşik) | değişiklik yok |
| Domain tam | 2794/2794 |
| Persistence Integration dışı | 356/356 |
| API Integration dışı | 823/823 |
| OpenAPI yeniden üretim | 964 yol, birleşik dosya ile aynı |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_critical_write_coverage` | OK |
| tsc | 0 |
| vitest (menü, DigitalAssets, EquipmentType, SetupChecklist, route, navigation, lens, i18n, help, App, CyberRecordsPanel, TechnicalWorkspace) | 23 dosya 1802/1802 |
| vitest `code-label-backend` + i18n (RAD-006 409 metinleri 17 dile eklendikten sonra) | 86/86 |
| PG `DigitalAssetInventoryTests` (3) | AUTHORED, **DEFERRED** |

## Açık
- IPv4 benzeri yazılım sürümü ("10.0.0.1") ağ adresi denetimine takılır (CYP-002/003 ile tutarlı).
- E26 uygulanabilirliği (sınıf/inşa tarihi) RAD-012 benzeri uygulanabilirlik motoruna aday; uzman doğrulaması gerekir.

## Bağımsız QA (14.12, alt-ajan, salt okuma) ve düzeltmeler
Blocker yok, 1 major, 6 minor.
- **M1 düzeltildi.** Tip onayı, üretici ve model bilinmiyorken kayıt "Beyan tamamlandı" görünüyordu. Kaynak L45 tip onaylarını sayıyor; bu üç alan da inceleme alanı (dokuz alan). Domain teorisi 9 alanı kapsıyor.
- **m3 düzeltildi.** "Gelecek tarih" sunucuda dünyanın en ileri takvim gününe (UTC+14) göre; istemci kullanıcının yerel gününü kullanıyor.
- **m5 düzeltildi.** Pasife alınmış kayıtta inceleme rozeti nötr, eksik alan uyarısı gösterilmiyor.
- Açık: m1 dört parçalı firmware sürümü ("2.1.0.4") ağ adresi denetimine takılıyor (CYP-002/003 ile tutarlı; müşteri ayarı adayı); m2 son kontrol gününün eskimesi için eşik yok (müşteri ayarı adayı, eşik uydurulmadı); m4 kayıt sayfası filo listesinden besleniyor (500 satır sınırı ötesinde doğrudan bağlantı bulunamaz); m6 kaynaktaki bakım kayıtları ve siber kontrollerin gemi bazında bu listede gösterilmesi yok.
- Doğrulama: build 0, Domain `CyberRecordPolicyTests` 46/46, Persistence Integration dışı 356/356, API `CyberRecordAuditContractTests` 12/12, OpenAPI farksız, tsc 0, vitest DigitalAssets/CyberRecordsPanel/i18n/help 1162/1162.

## Ek (14.12 06:30): QA m1/m2 müşteri ayarı oldu (alt-ajan 95538616 + 9de2e5e1, birleştirme bu dalda)
- Yeni şirket kuralı türü `CYBER_INVENTORY_RULE` (mevcut CompanyRule kalıbı: `config.draft` taslak, başka kişi `config.approve` onaylar, sürümlü, denetimli; Ayarlar › Şirket kuralları). Migration `20261214023823_CyberInventoryRuleKind` (`CK_CompanyRule_State` genişler).
- `VERIFICATION_MAX_AGE` (1–1830 gün): onaylı kural varsa daha eski `lastVerifiedOn` → `REVIEW_REQUIRED` + `lastVerifiedStale`; kural yoksa eşik yok, gün uydurulmaz.
- `DOTTED_SOFTWARE_VERSION`: yalnız yazılım sürümü alanında çıplak dört parçalı noktalı sürüme izin; önek/IPv6/MAC/port/sır/istismar metni hâlâ reddedilir, diğer alanlarda tam ağ denetimi.
- Dijital varlık sayfalarında kural paneli (eşik + revizyon veya "eşik tanımlı değil"), 17 dil, TR/EN yardım.
- **Dikkat:** kimlik dalından gelen `20261213144447_SystemAdministratorSelfApproval` migration'ındaki CompanyRules kısıt adımı NOT VALID yapıldı (en yeni adım tam listeyle denetler — kimlik dalının 0438f077 kalıbı). Zaten uygulanmış veritabanını etkilemez; kimlik dalı bu dosyayı değiştirirse birleştirmede dikkat.

## Birleşik doğrulama (14.12 06:40, parça kataloğu bağı + RAD-005 ayarları sonrası)
| Kontrol | Sonuç |
|---|---|
| Release build | 0/0 |
| `has-pending-model-changes` | değişiklik yok |
| Domain tam | 2836/2836 |
| Persistence Integration dışı | 357/357 |
| API Integration dışı | 832/832 |
| OpenAPI | 966 yol, birleşik dosyayla aynı |
| endpoint profilleri, S1 denetim, i18n, kritik yazma script'leri | OK |
| tsc | 0 |
| vitest (DigitalAssets, CompanyRules, CyberRecordsPanel, PartCatalog, EquipmentType, TechnicalWorkspace, EmissionApplicability, SetupChecklist, menü, code-label, i18n, help) | ilk koşu 19 zaman aşımı (HelpPanel, yük); ikinci koşu hatasız, HelpPanel tek başına 16/16 |
| PG (yeni RAD-005 ayar testi, parça kataloğu 2 test, Wave8/DemoFixture) | AUTHORED, **DEFERRED** |

## Bağımsız QA — kiracı ayarları (14.12 06:20, alt-ajan, salt okuma)
1 major, 3 minor. Doğrulanan: yalnız onaylı kural etkili, eşik yoksa gün uydurulmaz, sınır günü doğru, eski migration değişikliği uygulanmış DB'de etkisiz ve rollback/up güvenli.
- **Major düzeltildi.** Noktalı sürüm istisnası port, ikinci adres, "host/mask", ters eğik çizgi ön eki ve Unicode rakamları kabul ediyordu. Artık yalnız bütün değer `[v|V|r|R]a.b.c.d` (+ en fazla bir build/rev eki, yalnız ASCII rakam) ise izinli; aksi halde tam denetim. 8 yeni test vakası; yardım metni düzeltildi. Domain 2844/2844, API Integration dışı 832/832, vitest DigitalAssets + help-coverage 1011/1011.
- Açık minor: eskime hesabı UTC (batı saat dilimlerinde bir gün erken tetiklenebilir); decoder kuralın APPROVED durumunu ve 1830 üst sınırını ayrıca kontrol etmiyor (sunucu yalnız onaylıyı döndürür); kural kaldırılınca noktalı sürümlü eski kayıt düzenlemede 422 alır ve UI kural bağlamını açıklamaz; SYSADMIN-02 öz onayı açıksa "başka kişi onaylar" yardım ifadesi tam doğru değil.

## 14.12 07:50 eki
- Decoder (2403e3b0): sayfa yalnız `APPROVED` envanter kuralını ve 1–1830 gün eşiğini kabul eder (sunucu `CompanyRulePolicy.MaxIntervalDays`); vitest `DigitalAssetsWorkspace` 12/12.
- KARAR (UTC eskime): eşik günü UTC tarihine göre hesaplanmaya devam eder. Batı saat dilimlerinde uyarı en fazla bir gün erken çıkar; bu emniyetli yöndür (geç değil). Değiştirilmedi.
