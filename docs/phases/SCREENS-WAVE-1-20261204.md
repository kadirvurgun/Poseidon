# SCREENS-WAVE-1 — eksik analiz ekranları, birinci dalga

**Durum:** CI_GREEN_UAT_DEPLOYED, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP); bu ekranlar pilot iş listesine SP eklemez.

Dal `integration/full-screens-20261203` (taban `12248ef0`, PR #60 dalı). Kaynak liste: `docs/reports/screen-inventory-20261203.md`.

## Teslim edilen

13.05 listesinden 35 ekran kimliği açıldı. "Açıldı" = rota, sunucu yetkisi, gerçek kayıt ve kılavuz var; alan bütünlüğü ve PO kabulü değil.

| Paket | Ekran | Rapor |
|---|---|---|
| Parametreler ve sistem tanımları (54.01) | 1 | `SCREENS-PARAMETERS.md` |
| Yönetim panosu, raporlar, gösterge kataloğu (55.01) | 1 + kimliksiz 2 | `SCREENS-REPORTS.md` |
| İK: kişi, istihdam, organizasyon, atama (52.01) | 2 | `SCREENS-HR.md` |
| Teknik ve PMS | 11 | `SCREENS-TECHNICAL.md` |
| Bugün ve Komuta panelleri | 12 | `SCREENS-COMMAND.md` |
| Mürettebat ve yetkinlik | 8 | `SCREENS-CREW.md` |

Her paketin yapılmayan kısımları kendi raporunda. Öne çıkanlar: parametre değeri onaylanınca etkinleşmez; 10 standart raporun 7'sinin veri kümesi yok; izin, vardiya çizelgesi, sözleşme ve transfer yok; rotasyon planı onaylanamaz; siber hazırlık panosu yok.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| EF model / migration farkı | yok |
| Domain | 1723/1723 (QA düzeltmelerinden önce; Domain kodu sonra değişmedi) |
| Persistence, Integration hariç | 198/198 |
| API, Integration hariç | 551/551 |
| Frontend typecheck, lint, üretim derlemesi | temiz (üretim derlemesi QA düzeltmelerinden önce) |
| Vitest, tam koşu | 3253 testte 13 hata. 4'ü gerçekti, düzeltildi ve ilgili dosyalar geçti. 9'u `offline-shell-build`: yerel Node 22.15 ile taban `12248ef0`da da aynı 9 hata; taban CI'da yeşil. Tam koşu düzeltmeden sonra tekrarlanmadı |
| Script testleri | 693 koşu, 15 atlandı, 2 hata. Hatalar koşucunun `DOTNET_ROOT` ayarından; ayar olmadan aynı dosya geçti |
| PostgreSQL testleri | DEFERRED, yerelde koşmadı; CI gerekir |
| Tarayıcı yolculuğu, görsel kontrol | yapılmadı |
| Bağımsız QA | `5f1b4864` ve yeniden kontrol `5ed444ae`: ACCEPT-WITH-NOTES, engelleyici yok. Kod okumasına dayanır; yeşil CI şartıyla |

S1 güvenlik kapsamı 304/294/319 → 315/305/330 (İK 4, mürettebat 7 yazma ucu).

## Açık

CI (push ve pull_request), UAT dağıtımı, TR/EN dışındaki dillerin ve kılavuzların insan incelemesi, PO kabulü. `feature/screens-safety` ve `feature/screens-compliance-1` ikinci dalgadadır.

## CI turu 1 (`2b810738`, push 47216404673 ve PR 47216413488): kırmızı, iki koşuda aynı iki neden

- **PostgreSQL testleri 1230/1231.** `Hr_department_needs_independent_approval_active_parent_and_never_reuses_a_code` (`HrWorkspaceApiTests.cs:105`). Ürün hatası: İK bölüm ret kodlarından dördü `SecurityEventCodes` listesinde yoktu; ret denetimi yazılamadığı için istemci 409 ve nedeni yerine hata alıyordu. Kodlar eklendi; `Every_literal_command_refusal_code_is_registered` aynı boşluğu veritabanısız yakalar.
- **Kılavuz üretici** (`manual_role_unmapped:command-bridge:DPA / HSE`). 30 kılavuz dosyası el kitabında olmayan rol adı kullanıyordu; adlar 13.03 rol bölümlerine çekildi (İK, mürettebat planlama ve gemi yönetimi "Shore Operations" altında). Yerelde 14/14.
- Bu adımdan sonraki arayüz adımları (bileşen testleri, üretim derlemesi, tarayıcı testi) o turda koşmadı.

## Bağımsız QA, düzeltme `57747649`: REJECT (düzeltme eksikti)

`hr_department_parent_inactive` ve `hr_effective_in_future` politikadan değişkenle geçiyordu; ilk tarama görmedi, aynı CI testi bu yüzden düzeltmenin ardından da geçemezdi. İki kod eklendi. `Every_refusal_code_returned_by_a_domain_policy_is_registered` politika ret kodlarını tarar; kodlar eklenmeden önce düştüğü, eklendikten sonra geçtiği yerelde görüldü. PostgreSQL testinin kendisi CI gerektirir.

## CI `230d47d8` kırmızı, `51452a14` yeşil (04.12.2026)

- `230d47d8`: 1231/1231 test geçti; S1 kapısı `HrUpdateDepartment` için başarılı bir HTTP gözlemi bulamadı (329/330). Yalnız ret yolları test edilmişti; başarılı güncelleme testi eklendi, kapı değişmedi.
- `51452a14`: push 47295242525 ve PR 47295250674 dört işte yeşil. UAT'ye dağıtıldı (`UAT-DEPLOY-01.md`).
- Açık: `51452a14` için birleştirme öncesi bağımsız QA kaydı (son QA kararı `230d47d8` içindir; aradaki fark tek test), PO kabulü.
