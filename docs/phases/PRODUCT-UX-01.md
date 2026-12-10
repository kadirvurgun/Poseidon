# PRODUCT-UX-01 — Liste grid'i ve gemi/römorkör tanımları (11.12.2026)

Kaynak: `docs/analysis/product-ux-gap-20261211.md` (UX-01, MD-01). Dal `feature/product-ux-20261211`. Durum: **yerel doğrulanmış alt paket**; CI ve bağımsız QA bekleniyor. Canonical sprint kapısı değildir.

## Teslim edilen davranış
- **UX-01 EntityGrid** (`frontend/src/components/patterns/EntityGrid.tsx`): standart liste grid'i; sütun başlığından sıralama (`aria-sort`), sütun filtreleri ve kaldırılabilir filtre çipleri, Türkçe karakter duyarsız arama, istemci/sunucu sayfalama, tekli/çoklu seçim, Yeni/Görüntüle/Düzenle/Sil/Pasife al komutları (seçim kuralı ve pasiflik gerekçesi), satır içi onay, çift tık/Enter ile açma, BOM'lu ve formül enjeksiyonuna karşı korumalı CSV, sorgunun adres çubuğunda tutulması; 17 dil.
- **MD-01 Gemiler ve römorkörler**: müşteri kendi filosunu Tanımlamalar › Gemiler ve römorkörler sayfasından tanımlar. Liste tüm filoyu gösterir (gemi seçici gerekmez); IMO/bayrak/tip/klas/GT mevzuat profilinden okunur (tek kaynak; okunamayan profil "Gizli"); kayıt sayfası; pasife alma (gerekçe zorunlu, idempotent, sürüm kontrollü, denetimli; kayıt silinmez) ve aktifleştirme.

## Doğrulama (yerel, 11.12.2026)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata, 0 uyarı |
| Domain testleri | 2457/2457 |
| Persistence unit | 310/310 |
| API EndpointProfileRegistryTests | 4/4 |
| API WorkspaceMenuLabelTests | 1/1 |
| `ef migrations has-pending-model-changes` | değişiklik yok |
| scripts test_s1_audit_contract, test_endpoint_profiles | OK |
| Frontend typecheck, lint | geçti |
| Vitest product + components + i18n + help | 4635/4635 |
| Vitest tam | 13 hata → düzeltmelerden sonra yalnız `scripts/offline-shell-build.test.ts` (9, bilinen Node 22 yerel ortam farkı) |
| API PostgreSQL entegrasyon (VesselRegistryTests vd.) | DEFERRED — Docker 20 sn içinde yanıt vermedi; CI'da koşacak |
| Playwright | koşulmadı |

## Açık kalanlar
Bağımsız QA; pasif gemi seed'i; araç seçicide pasif gemi davranışı; RAD-006 kimlik geçmişi; `status_unchanged` için ayrı UI mesajı; UAT'ta `esra` rol yetkisi.
