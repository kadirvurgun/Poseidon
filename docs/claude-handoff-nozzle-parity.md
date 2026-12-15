# Claude handoff: Nozzle paritesi

STATUS: IN_PROGRESS (15.12.2026)
Plan ve kabul ölçütleri: `docs/analysis/nozzle-parity-plan-20261215.md`. Araştırma: `docs/analysis/nozzle-research-20261215.md`.
Entegrasyon dalı `feature/nozzle-parity-20261215` (worktree `.runtime/worktrees/nozzle-parity`), product-ux 213d0c9d birleşik. Hiçbir şey push edilmedi.

## Dalga 1
| Paket | Dal | Durum |
|---|---|---|
| NP-03 | `feature/np-notices-20261215` (085b5ed9) | QA 1: **REJECT** (3 major, 9 minor); yazar ajan düzeltiyor, sonra yeniden QA |
| NP-01/02 | `feature/np-readiness-20261215` (a2e06c31) | Yazıldı; emniyet QA'sı sürüyor |
| NP-12 | `feature/np-purchasing-20261215` | Yazılıyor |

Açık sorular (NP-01/02): tatbikat günü sefer içinde dolunca CONDITIONAL → uzun sefer hiç RELEASE alamaz (öneri: son günden önce planlanmış tatbikat kaydı varsa PASS); 60.02 hava kaydında ikinci kişi doğrulaması; ek açılan sertifika ve römorkör personel/ekipman kontrolleri.

## NP-03 QA 1 bulguları (085b5ed9)
Major: (1) isteğe bağlı kuralın `CANCELLED/muted` satırı zorunlu hatırlatmayı yutuyor (`DueNoticeEngine.cs:145-148`); (2) eskalasyon süresi her eşikte baştan başlıyor, 90/60/30 + 45 gün hiç çalışmıyor (`:87-91`); (3) migration Down, gelen kutusunda hatırlatma varken `CK_InboxNotice_Shape` ile düşüyor.
Minor: zehirli satır sınırsız deneniyor ve kuyruğu/kaynağı durduruyor; alıcı yokken eskalasyon süresi işliyor; yeni sürümdeki yeni role mevcut adım söylenmiyor; gelen kutusu ve teslimat listesi modülün okuma kuralını tam uygulamıyor; iki gemili kişinin yenilemesi; kişi x kayıt sorgu maliyeti; "Vize" çevirisi ve "Teslim edildi"; menü yeri.
Kararlar: eskalasyon saati kayıt + son tarih için ilk gerçek teslimden başlar, eşikte sıfırlanmaz; yeni sürümle eklenen role mevcut adım bir kez söylenir.

## Sıra
1. QA bulgularını paketin kendi dalında düzelt, yeniden denetlet.
2. Dalları entegrasyona tek tek birleştir: i18n 3 yollu JSON, S1 sayıları/sözleşmeler, OpenAPI + `npm run generate:api` yeniden üretilir, her migration birleşik model üzerinde `dotnet ef` ile yeniden üretilir.
3. Menü: `due-notices` → Ayarlar (şirket kurallarının yanı); `tug-weather` → `tug-readiness` altı. NP-12 yeri kendi faz belgesinde.
4. Yeni ekranlar 390/768/1024/1440 px, 44 px dokunma hedefi ve RTL'de kontrol edilir.
5. Dalga 2: NP-13 finans + tedarikçi portalı; NP-05 emisyon/EPI + NP-04 dinlenme; NP-11 + NP-06; NP-09 + NP-07. Dalga 3: NP-14, NP-10, NP-08, NP-15.
6. Tek bundle PR; CI + bağımsız QA yeşilse merge, sonra UAT.

## Sahiplik
Diğer oturum (product-ux): iş emirleri, arızalar, noon, izinler, kalan teknik ekranlar, sertifika, emniyet, risk değerlendirmesi, römorkör, personel (profil/rotasyon/vardiya hariç), mevzuat, denetim, siber. Bize ait: ShipRecordsPanel üstüne ek, emission-applicability, watchkeeping, risk kütüphanesi, crew profile, stok/sipariş ekranları. Paylaşılan dosyayı değiştirmeden önce haberleş.
Yöntem: en fazla 3–5 ajan; ortak talimat `C:/Users/avurgun/AppData/Local/Temp/claude/s/551903108718/scratchpad/np-brief.md`.
