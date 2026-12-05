# SCREENS-WAVE-8 — bilgi ekranları ve teknik alanlar, sekizinci dalga

**Durum:** LOCALLY_VALIDATED_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-8-20261204` (taban: dalga 7, `ac51d171`).

| Paket | İçerik | Rapor | Bağımsız QA |
|---|---|---|---|
| Bilgi | Yük hazırlığı, emniyet kültürü, müşteri değeri, kayıtlar üzerinde soru (Copilot), gizli bildirim metinleri | `OPEN-KNOWLEDGE.md` | `982809c4` ACCEPT-WITH-NOTES |
| Alanlar | Günlük kayıt, duruş, iş emri, bakım işi, ekipman ve parça alanları; liman ve tedarikçi listesi | `FIELDS-WORK.md` | `44fa3fb9` ACCEPT-WITH-NOTES |
| UAT betikleri | Kilit, geri dönüş, yedek, yetki profilleri | `docs/uat-runbook.md` | `8bd82b08` ACCEPT-WITH-NOTES |

Son bağımsız QA: Copilot `fca12c04` ve birleştirme `d4594e5b` ACCEPT-WITH-NOTES. Notların düzeltmeleri `3712ccd4` (liste numarası) ve `5be12a12` (geri dönüşte kurallar korunur, test sırası) yeniden denetlenmedi.

- Birleştirme: iki paket de kural türü listesini değiştirdi; `Wave8CompanyRuleKinds` listeyi birleştirir, geri dönüş satırları korur.
- S1 sayıları 481 yazma rotası / 467 kritik rota / 492 kritik işlem, 14 gözlem.
- UAT: `Integration__TestPartner__Enabled` ve `Import__TrialCommitEnabled` artık `infra/uat/compose.uat.yaml` içinde. Copilot yalnız `TEST_EXTRACT` ile açılır; gerçek servis hiç çağrılmadı.

## Doğrulama (yerel, 05.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build, EF model farkı | 0 hata, 0 uyarı; fark yok |
| Domain / Persistence / API (Integration hariç) | 2155 / 267 / 682 geçti |
| Typecheck, lint, OpenAPI, `api.d.ts`, rota envanteri | temiz, yeniden üretildi; 196/196 rota |
| Vitest, tam koşu (`0ad0127e`, yük altında) | 3705 geçti, 10 hata: 9'u bilinen `offline-shell-build` (Node 22), 1'i `WorkOrderWorkspace` 5 sn süre aşımı; üç durumu deneyen test üçe bölündü, kontroller aynı, tek başına geçti |
| Betik testleri (`0ad0127e`) | 738, 16'sı atlandı, hata yok |
| PostgreSQL testleri, tarayıcı, üretim derlemesi | DEFERRED, CI |

## Teşhis koşusu 47436791000, `3f02a61d` (yalnız yeni testler, PostgreSQL)

Persistence 144/144, API 89/90. Düşen `A_crew_assignment_is_named_without_the_person_...` test hatasıydı: kişi adı yazma yetkisi kaldırıldıktan sonra kayıt açılıyordu, sunucu haklı reddetti (`RecordReferenceApiTests.cs:205`). Kişi artık yetki kaldırılmadan kaydedilir; sunucu kuralı değişmedi.

Sonraki koşular: 47438346183 (`5be12a12`) persistence 145/145, API 89/90; aynı test bu kez iş emri adlarını okumak için gereken üç yetkiden ikisi eksik olduğundan düştü. 47440366830 (`989ead0b`) yalnız bu test: geçti. Geri dönüş testi `Wave8MigrationTests` gerçek sunucuda geçti.

## Açık

- Copilot P2: kısmen kaynaklı cümlede hangi sözlerin kaynağı olduğu gösterilmiyor. Gerçek şirket verisiyle açılmadan önce yapılmalı (`OPEN-KNOWLEDGE.md`).
- Doğrulanmış duruşun geri gönderilmesi yalnız sabit neden kodu saklar; düzeltilen sayım ekranda "düzeltildi" diye görünmez.
- Seçim listesinin sayfaları ortak bir an görüntüsü kullanmaz; iki sayfa arasında kaydedilen kayıt bir kez eksik veya iki kez görünebilir.
- Copilot, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü.

## Tam CI, `8c212dc7`: kırmızı (push 47442366656, pull_request 47442383001)

Yalnız "Offline user manual generator tests" düştü: `manual.test.ts:64`, iş emri kılavuzunun 1. adım görüntüsü TR ve EN kılavuzda iki kez. Neden: 2. adımın altındaki girintili madde numaralı listeyi ikiye bölüyordu; üretici ikinci listenin ilk maddesine görüntüyü yeniden koydu. Girintili maddeler (iş emri, sefer) adım cümlesine katıldı. Yerel: kılavuz testi 14/14, yardım vitest 1015/1015. Diğer bütün işler yeşildi.
