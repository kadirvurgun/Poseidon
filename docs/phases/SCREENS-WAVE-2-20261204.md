# SCREENS-WAVE-2 — eksik analiz ekranları, ikinci dalga (yalnız okuma)

**Durum:** LOCALLY_VALIDATED_QA_AND_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-2-20261204` (taban: dalga 1, PR #61). "Açıldı" = rota, sunucu yetkisi, gerçek kayıt ve kılavuz var; alan bütünlüğü ve PO kabulü değil. Çoğu kısmi ekran, kaynağı olmayan bölümü "yapılandırılmadı" gösterir.

| Paket | Ekran | Rapor |
|---|---|---|
| Uyum 1 (mevzuat kütüphaneleri, değişiklik) | 23 | `SCREENS-COMPLIANCE-1.md` |
| Filo ve Operasyonlar | 17 | `SCREENS-READONLY-A.md` |
| Doküman, Platform, Yönetim, Sistem | 9 | `SCREENS-READONLY-B.md` |
| Uyum 2 (PSC, ISPS, BWM, sertifikasyon, kontroller) | 16 | `SCREENS-COMPLIANCE-2.md` |

Yeni yazma ucu, migration, yetki yok; S1 kapsamı dalga 1 ile aynı. Tek yeni uç `GET /api/v1/regulatory-screens/{screen}`.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

Release build 0 hata/0 uyarı; Domain 1783, Persistence 199, API 551 (Integration hariç) geçti; typecheck ve lint temiz; `vitest run src` 3323 geçti; kılavuz üretici 14/14. PostgreSQL testleri, üretim derlemesi, tarayıcı yolculuğu, script testleri: bu dalda koşmadı (DEFERRED). Yeni EF sorguları gerçek PostgreSQL'de henüz çalışmadı.

## Açık

Bağımsız QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü. Kayıt altyapısı olmadığı için açılmayan ekranlar paket raporlarında. `feature/screens-safety` bu dalgada yok: S1 kapsamına 7 işlem eklenmesi kullanıcı kararı bekliyor.
