# PRODUCT-UX-27 — RAD-007-S3 etiket/plaka fotoğrafından ekipman eşleştirme önerisi

Durum: AUTHORED_LOCALLY_VALIDATED. PG integration testleri yerelde DEFERRED (Docker yanıtsız); CI'da koşacak. Bağımsız QA henüz yapılmadı.
Kaynak: `docs/requirements/po-rad-20261210.md:15` (RAD-007), tasarım `docs/analysis/rad-007-photo-inspection-20261225.md` §10. AI-INT-008: insan onayı olmadan kayıt değişmez.

## Teslim edilen davranış
- `PhotoNameplateDraft` (migration `20261229194446_Rad007PhotoNameplateDrafts`). Temiz bir gemi fotoğrafı pinlenir; YZ servisi üretici/model/seri no okur (`READ` / `UNREADABLE` / `NOT_PRESENT`). Şema dışı cevap FAILED olur.
- Sunucu yalnız aynı geminin ekipmanlarından öneri listeler: önce seri no, sonra üretici+model, sonra model. Öneri asla seçim değildir.
- Kişi ekipmanı ve gördüğü sürümü seçer. İsterse değerleri kendisi yazar. Yalnız yazılan ve farklı olan alanlar tek bir ekipman revizyonu olarak aynı SERIALIZABLE işlemde kaydedilir. `AppliedFields` kapalı kodla tutulur; değer yazmadan bağlama serbesttir.
- API `/api/v1/equipment-photo-drafts/{vessel}`: liste, tek kayıt, oluştur, read, confirm, reject. Yetkiler: istek için `equipment.write` + `file.read` + `ai.copilot.read`; karar için `equipment.write`. İkisi de yalnız insan yapabilir. Audit yalnız kapalı kodlar içerir; plaka değeri ve gerekçe yazılmaz.
- Web: ekipman ekranında (`TechnicalWorkspace`) kapalı duran "Etiket fotoğrafından ekipman" paneli (`PhotoNameplatePanel`).
  - Okunan değerlerde "doğrulanmadı" etiketi ve düşük güven vurgusu var.
  - Adaylar önceden seçili gelmez; gemideki diğer ekipman da seçilebilir.
  - Alanlar boş başlar; okunan değerler yalnız kişi düğmeye basınca alanlara kopyalanır.
  - "Ne değişecek" önizlemesi var. Çevrimdışıyken düğmeler kapalı; 409'da yeniden yükleme sunulur. 17 dil.

## Gerçek doğrulama (29.12.2026, yerel)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata / 0 uyarı |
| `has-pending-model-changes` | değişiklik yok |
| Domain (tümü) | 3640/3640 (yeni `PhotoNameplatePolicyTests` 35/35) |
| Persistence unit | 414/414 (`PhotoDraftStorageGuardTests` 5/5, nameplate guard vakası dahil) |
| API Integration dışı | 1020/1020 (S1 kapsam sayıları 802/755/790) |
| Script: endpoint_profiles 6, pre_pilot_security_gate 16, regression_inventory 15, s1_audit_contract 1 | 38/38 OK |
| OpenAPI dışa aktarma | 1205 yol, yalnız ekleme |
| vitest `PhotoNameplatePanel` + `TechnicalWorkspace` | 43/43 |
| vitest S2 paneli + i18n testleri (alt-ajan koştu) | 15/15 + 65/65 |
| `tsc -b` | 0 |
| eslint (değişen 4 dosya) | temiz |
| `test_i18n_untranslated` | OK |
| PG `PhotoNameplateApiTests` (2 vaka) | yerelde DEFERRED; CI 52604761058 (f9ca44f9) 9/9 yeşil |

## Varsayımlar / açık
- Pasif ekipmana bağlama engellenmedi; ekipman kaydı pasifken de düzenlenebiliyor. Aday listesinde ekipmanın durumu görünür.
- Alanı boşaltma (değer silme) bu akışta yok; ekipman ekranından yapılır.
- Eşzamanlı iki `/read` isteği servisi iki kez çağırabilir; yalnız biri yazar (S1/S2 ile ortak, kabul edilen yarış).
- `TechnicalWorkspace.test.tsx` içinde panel düğmesi için ayrı test yok.

## Bağımsız QA (29.12.2026, alt-ajan, f9ca44f9)
Blocker ve major bulgu yok. 4 minor + 1 nit çıktı:
1. Commit öncesinde yetki yeniden okunmuyordu (S1/S2 ile ortak açık). **Düzeltildi:** Confirm, commit'ten hemen önce `MembershipSessionGate.RecheckAsync` + `CanDecide` + kapsam kontrolü yapıyor. Yetki geri alındıysa 403 döner ve ekipman revizyonu geri alınır.
2. 409 sonrası "Yeniden yükle" ekranın ekipman listesini tazelemiyordu. **Düzeltildi:** `onChanged` de çağrılıyor; vitest vakası eklendi (8/8).
3. Liste isteği süresi dolmuş taslaklar için de ekipman yüklüyordu. **Düzeltildi:** Ekipman yalnız süresi dolmamış, karara bağlanmamış READ taslak için okunuyor. SQL ön filtresi açık kaldı.
4. Ekipman provenance'ı değişmiyordu. **Düzeltildi:** Değer yazılan ekipman `UserDeclaredUnverified` olur.
5. Nit, açık: BMP dışı harflerde istemci ve sunucu karakter kuralı ayrışıyor. Sunucu reddeder, yani güvenli taraf; plakada pratikte görülmez.

Düzeltme sonrası: build 0/0, API unit 1020/1020, vitest 8/8, eslint temiz. PG testleri DEFERRED → CI.
