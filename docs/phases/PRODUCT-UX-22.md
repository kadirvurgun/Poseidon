# PRODUCT-UX-22: RAD-005 dijital altyapı ve ağ envanteri (14.12.2026)

Durum: **AUTHORED + yerel hedefli doğrulama**. PG DEFERRED (Docker yok). Bağımsız QA yapılmadı. Push yok.

Kaynak: `docs/requirements/po-rad-20261210.md` RAD-005 → PO belgesi L43–L46 (gemi başı ağ cihazları, sertifika/tip onayı, yazılım sürümü, bağlantı durumu, bakım, siber kontroller); aktif set 07.01 `IND-004` (IACS UR E26, sınıf/inşa tarihine bağlı — mevzuat yükümlülüğü olarak uygulanmadı), 08.02 p79, 63.06 CYP-004.

## Teslim (alt-ajan d66e5276 + f8e8f668, birleştirme 125973b3)
- Yeni modül yok: mevcut CYP-004 siber sistem envanteri (`CyberAsset`) genişletildi — cihaz sınıfı, üretici, model, yazılım sürümü, tip onayı, bağlantı durumu, son kontrol günü. Eski sürümler null = Bilinmiyor. Migration `20261213235645_DigitalAssetInventory`.
- Altı zorunlu envanter alanından biri eksikse `REVIEW_REQUIRED`; hepsi doluysa `DECLARED_COMPLETE` (yalnız beyan; güvenli/onaylı değil, yeşil gösterilmez).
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
