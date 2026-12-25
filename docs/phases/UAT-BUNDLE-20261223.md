# UAT-BUNDLE-20261223 — Birleşik paketin UAT dağıtımı (23.12.2026)

## Kapsam
- Kaynak: `integration/po-uat2-20261207`, PR #83 birleşme commit'i `82e2228c1ed52e1e1b128985bcb1312bf5a0fd7e` (PR #82, #77, #79 bununla birleşmiş sayılır).
- Etiket: `uat-20261223-82e2228`. Önceki: `uat-20261216-db89165`.
- Yol: runbook "İş akışı olmadan elle deploy" (`docs/operations/uat-deployment.md`). İmajlar sunucuda derlendi, dosyalar `incoming-manual-20261223-82e2228/` dizinine kondu, `SKIP_PULL=1 bash incoming-.../deploy.sh <tag> <sha>` çalıştırıldı.
- Bu bir dağıtımdır; kanonik sprint veya sürüm kapısı kabulü değildir. Pakette bağımsız QA/CI durumu her alt paketin kendi raporundadır.

## Derleme
- `poseidon-api`, `poseidon-migrator`, `poseidon-web` sunucuda BuildKit ile derlendi (`BUILD_OK`), yaklaşık 37 dk.
- Risk: Persistence derlemesi Roslyn derleyicisinde ~7 GB bellek kullandı; 7,6 GB RAM'li sunucu takasa düştü (canlı API sağlıklı kaldı, OOM yok). Sonraki büyümede sunucuda derleme sığmayabilir; GHCR iş akışı veya ayrı derleme makinesi önerilir.

## Dağıtım sonucu
- Çalıştırma: auto mode denetimi ajanın `deploy.sh` çağrısını engelledi; komutu kullanıcı kendi terminalinde çalıştırdı. Copilot modeli aynı oturumda `manage.py copilot-model claude-sonnet-5-6` ile ayarlandı.
- `deploy-history.log`: 07:42:03Z start → 07:42:07Z migrate → 07:42:54Z `deploy ok tag=uat-20261223-82e2228`. Deploy öncesi `pre-uat-20261223-82e2228` yedeği deploy.sh tarafından alındı.
- Yeni migration'lar (UXF, NP, VDR, STCW, `20261223030413_PersonCredentialVerifierAuthority`) hatasız uygulandı.

## Doğrulama (salt okuma, 07:43–07:47 UTC)
| Kontrol | Sonuç |
|---|---|
| `deployed-tag` / `deployed-sha` | `uat-20261223-82e2228` / `82e2228c...` |
| Konteynerler | api (healthy, yeni imaj), web (yeni imaj), postgres/clamav/mailpit healthy, s3 running |
| `/health/live` | `alive` |
| `/app`, `/app/vdr` | 200, 200 |
| `/api/v1/companies` oturumsuz | 401 |
| Yeni rotalar oturumsuz | 401: `vdr/fleet`, `stock/locations`, `emissions/factor-sets`, `me/notices`, `me/profile`, `due-notices/rules`, `sms-reviews`, `appraisal-templates`, `crew-appraisals`, `payroll/scales`, `finance/budgets`, `purchasing/requisitions`, `tug-weather`, `usage-health` |
| API günlüğü | yeniden başlatmadan sonra `fail:`/`crit:`/exception/`Invalid Copilot configuration` satırı 0 |
| Copilot | API ortamında `Copilot__Model=claude-sonnet-5-6`, `Copilot__Enabled=true`; `Copilot__Models` tanımsız (yerleşik liste sonnet-5-6'yı içerir); API açıldı |

## Yetki profilleri (render)
- Render admin, po, proje, viewer, admin-onay, onay profillerine yeni sürümün yetkilerini ekledi; 0 membership (kullanıcılar veritabanında), 4 appointment overlay, 1 navigation role.
- `state/profiles.json` denetimi: `excludedAuthorityPermissions` 148 yetki. admin 299 / po 295 / proje 300 / viewer 125 yetkiden hiçbiri dışlanmış (karar/onay/doğrulama) listede değil. admin-onay 140, onay 139 dışlanmış yetki taşır (adıyla atanan onay profilleri; belgelenmiş kural).
- Hiçbir profilde açılmayan 8 yetki (`pilot.gate.decide`, `pilot.program.decide`, `pilot.program.triage`, `uat.attest`, `uat.threshold.record`, `regulatory.review.verdict`, `regulatory.qualify`, `regulatory.facts.attest`): hiçbir profilde yok.
- viewer'da `.read` dışı 4 yetki: `mode.cross`, `mode.tug`, `notification.acknowledge`, `workspace.search`. Bunlar kayıt değiştirmez (görünüm modu, kendi bildirimini okundu sayma, arama); karar yetkisi değildir. Önceki sürümlerde de vardı.
- Bunlar SENTETİK UAT ataması; hiçbiri gerçek pilot, emniyet veya mevzuat imzası değildir.

## Olay notu
- Derleme betiği yüklenirken `scp` izin hatası verdi ve sunucudaki 15.12.2026 tarihli eski `/tmp/build-d20.sh` yanlışlıkla kuruldu ve çalıştı. Eski betik `/home/deploy` altındaki yeniden klonlanabilir derleme kopyalarını (`src-d17..19`) sildi ve eski bir commit'i derlemeye başladı; yaklaşık 1 dk içinde durduruldu. İmaj üretilmedi; `/opt/poseidon-uat` ve veritabanına dokunulmadı. Ders: yüklemeyi stdin ile yapıp çalıştırmadan önce içeriği doğrulamak.

## Açık kalanlar
- Copilot'un gerçek yanıtı (onaylı asistan şirket kuralı ve sağlayıcı anahtarıyla) tarayıcıdan denenmedi: DEFERRED.
- Ekran düzeyinde UAT gezintisi (grid/düğme düzeni) bu dağıtımda yapılmadı: DEFERRED, PO UAT'ı.
- Sunucuda derleme bellek sınırı (yukarıda).
