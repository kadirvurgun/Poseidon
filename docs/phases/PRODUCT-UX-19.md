# PRODUCT-UX-19 — OFF-10 bulguları F1 (iş emri kuyruğunu yeniden açma) ve F3 (lab hazırlığı)

Durum: **AUTHORED_UNVERIFIED** (yerel hedefli testler geçti; lab yolculuğu ve PG DEFERRED, bağımsız QA yok, push yok).
Kaynak: `docs/phases/PRODUCT-UX-18.md` bulguları OFF-10-F1 (major), OFF-10-F3; RAD-001-AC1/AC5.
Dal: `feature/product-ux-20261211`. Commit'ler: `b201b6a8` (F1), `50a2f362` (F3, alt-ajan) + birleştirme `187c3f9f`.

## Teslim edilenler
- **F1 (major) düzeltildi.** Sorun: `WorkOrderOfflinePanel` her "Hazırla"da `authorize(..., null)` ile yeni kayıt açıyordu. Bu yüzden yenilemeden sonra eski kayıttaki şifreli kuyruk (kanıt ve tamamlama beyanı) arayüzden açılamıyordu.
  - `WorkOrderOfflineApplication.prepare()` önce sunucudaki envanteri (`GET work-order-offline/{wo}`) okur.
  - Geri alınmamış ve saklama süresi dolmamış ilk kaydı, bu cihazda anahtarı varsa yeniler (`/renew`).
  - Anahtar yoksa (`key_lost_data_retained`) veya kayıt 403/404 dönerse kaydı atlar. Hiçbir kayıt açılamazsa yeni kayıt açar. Bu, iş izni ve risk panellerindeki desenle aynıdır.
  - `authorize()` istenen kayıttan farklı bir kayıt için yenileme yanıtı gelirse 403 ile reddeder.
- **F3 (alt-ajan, bu dalın b201b6a8 tabanında):**
  - `scripts/bundle_offline_acceptance_fixture.py`: saf plan/politika/descriptor fonksiyonları. Politikalar yalnız lab yazarına bağlanır. Operatörün mevcut yapılandırması üzerine yazılmaz, çakışma reddedilir. Görev ayrılığı (yazar ≠ release eden) zorunludur.
  - `scripts/bundle_offline_acceptance_provision.ts`: gerçek oturum ve denetimli API ile IN_PROGRESS iş emri hazırlar (taslak → `lab-reviewer` RELEASE → yazar START). Fixture dosyasını yayımlar.
  - `bundle_oidc_lab.py`: `prepare_offline_acceptance_policies` ve `prepare_offline_acceptance_work_orders` eylemleri.
  - **OFF-10-F4 (yeni, düzeltildi):** yolculuk iş emri durumunu kökten `.state` olarak okuyordu. Doğrusu `.current.state`.
  - Lab giriş noktası `py scripts/bundle_oidc_lab.py register_browser`; düz `oidc_lab.py` değil. Hazırlık sırası `PRODUCT-UX-18.md` içinde.

## Doğrulama (gerçekten koşulanlar)
| Komut | Sonuç |
|---|---|
| `npx vitest run src/product/work-order-completion-offline.test.tsx` | 23/23 (4'ü yeni F1 testi) |
| `npx vitest run offline-refusal.test.ts work-order-execution-api.test.ts WorkOrderExecution*` | 19/19 |
| `npx tsc -b --noEmit` | 0 hata |
| `py -m unittest discover -s scripts -p test_bundle_offline_acceptance_fixture.py` (birleşik dalda) | 13/13 |
| Alt-ajan: bundle betik regresyonları (fixture_plan 20, foundation 10, qualified 11, object_root 24, lab_runtime 22, crew_boundary 8, api_test_gate 33) | OK |
| Alt-ajan: node manifest testleri | 3/3 |

## DEFERRED / açık
- OFF-10 Playwright yolculuğu ve bundle hazırlık eylemleri gerçek lab'da koşmadı (Docker yok). RELEASE/START gövdeleri ve host yeniden başlatma sınanmadı.
- F1'in gerçek tarayıcıda (IndexedDB + SW) yenileme sonrası davranışı, yolculuğun 5. adımında sınanacak.
- Gözden geçirene eklenen `workorder.release` izninin mevcut register vakalarına etkisi koşuyla doğrulanmadı.
