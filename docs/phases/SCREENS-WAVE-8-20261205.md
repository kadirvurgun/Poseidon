# SCREENS-WAVE-8 — bilgi ekranları ve teknik alanlar, sekizinci dalga

**Durum:** LOCALLY_VALIDATED_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-8-20261204` (taban: dalga 7, `ac51d171`).

| Paket | İçerik | Rapor | Bağımsız QA |
|---|---|---|---|
| Bilgi | Yük hazırlığı, emniyet kültürü, müşteri değeri, kayıtlar üzerinde soru (Copilot), gizli bildirim metinleri | `OPEN-KNOWLEDGE.md` | `982809c4` ACCEPT-WITH-NOTES |
| Alanlar | Günlük kayıt, duruş, iş emri, bakım işi, ekipman ve parça alanları; liman ve tedarikçi listesi | `FIELDS-WORK.md` | `44fa3fb9` ACCEPT-WITH-NOTES |
| UAT betikleri | Kilit, geri dönüş, yedek, yetki profilleri | `docs/uat-runbook.md` | `8bd82b08` ACCEPT-WITH-NOTES |

QA notlarının düzeltmeleri (`80d492ef..fca12c04`, `44fa3fb9..1e10c069`) ve birleştirmenin kendisi denetlenmedi.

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
