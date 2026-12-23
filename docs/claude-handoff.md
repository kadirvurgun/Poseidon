# Claude handoff

STATUS: IN_PROGRESS
Güncelleme: 2026-12-21 (Claude Opus 5.5)

## Aktif çalışma (21.12.2026) — STCW kişi belgeleri (PO UAT 19.12.2026)
- Dal `feature/stcw-person-credentials-20261221`, worktree `.runtime/worktrees/stcw-person` (taban `origin/feature/product-ux-20261211`). `frontend/node_modules` npm ci ile kurulu (junction değil).
- Biten: STCW-01 (kişi belgesi) ve STCW-02 (belge türü kataloğu, dört göz, 30 aday STCW türü, kişi formunda katalogdan seçim). Raporlar: `docs/phases/STCW-PERSON-CREDENTIALS-01.md`, `-02.md`. Plan: `docs/analysis/stcw-person-credentials-20261221.md`.
- CI: 4829d41b koşusu (50691872860) kırmızıydı. Teşhis: 405 test yardımcısı, eski OpenAPI, S1 sabit sayıları, taslak tarih kısıtı (409), 409 metinleri. Düzeltmeler 6124eaa7, 79bc6547 ve 3736836a ile push edildi. Yeni koşunun sonucunu oku (protokol: 2 başarısız düzeltmeden sonra dur). RiskAssessmentWorkspace iki test CI'da bir kez kırmızı, yerelde yeşil; değişiklikle ilgisiz, tekrar ederse ayrıca teşhis et.
- Sıradaki: matris gereksinimi ve pozisyon "Gerekli sertifikalar"ın katalog koduna bağlanması (+ uygunlukta yerine geçme); STCW-03 (bildirim kademeleri, alıcılar, haftalık e-posta), STCW-04 (Advisory'de aşılamayan yasal kapı, römorkör haftalık plan), STCW-05; düzenleyici girdi zinciri kişiye taşınacak; 15 dilin çevirisi; CI yeşilse entegrasyon PR'ı + bağımsız QA + UAT.

## VDR faz 1 (21.12.2026) — tamam, birleşme bekliyor
- PO talebi: test-po/5 (PS-VDR-AN-01). Dal `feature/vdr-20261221` (taban product-ux @7687b367 = PR #78 head), worktree `.runtime/worktrees/vdr`.
- Teslim: backend + migration `VdrPhase1` + seed + sözleşmeler + `/app/vdr` + 17 dil. Rapor `docs/phases/VDR-PHASE1-20261221.md`.
- Yerel: Domain 2877/2877, API birim 853/853, Persistence 360/360, tsc/lint temiz; PostgreSQL `VdrApiTests` CI'de.
- CI 50689153394 kırmızıydı (VDR işlemleri `AuditMetadata.RiskOperations` listesinde yoktu; yardım ve 409 cümleleri eksikti). Düzeltildi, push 1/2.
- PR #79 açıldı (taban product-ux). QA yeniden kontrol (ajan a81d8a931f281a6bb) istendi.
- CI 50701056335: yalnız VdrApiTests.cs:204 (092bbaca ile düzeltildi, push 2/2). CI 50709554682: 1703/1703 test PASS, kritik yazma kapsamı 663/664 RED (VdrApplicabilityAssess gözlenmedi + VDR satırlarında before/after kanıtı yok). Düzeltme yerel commit'te, PUSH EDİLMEDİ: CI protokolü durma sınırı (3 kırmızı koşu), kullanıcı onayı bekleniyor. Kullanıcı onayıyla 25782b46 push edildi; CI 50742939586: kapsam PASS, istemci denetim sözlüğü (VDR) ve kararsız VoyageRecordsPanel testi RED. Sözlük düzeltmesi yerel commit, push edilmedi. Kullanıcı onayıyla 3d929984 push edildi: CI 50785591723 6/6 YEŞİL, bağımsız QA ACCEPT. STATUS: DONE_AWAITING_MERGE (önce #78, sonra #79; UAT main push ile otomatik). Worktree kaldırıldı.
- Sıradaki (onaydan sonra): push, CI sonucunu oku (CI hata protokolü), PR (taban product-ux; #78 birleşince yeniden hedefle), UAT dağıtımı, worktree temizliği (önce node_modules junction).

## Durduruldu (11.12.2026, kullanıcı isteği) — kaldığın yer
- Dal `feature/local-identity-20261209` (PR #72), worktree `.runtime/worktrees/local-identity`.
- Son push c550fdb9 (CI sonucu henüz okunmadı). Yerelde push edilmemiş: 63c82dd0 (TenantRole testi Ok<T> yardımcısı durum/kodu kapı formatında raporlar).
- CI ilerleme: PG 9→3 kırmızı. c550fdb9 düzeltmeleri: external-logins sorgusu (EF çeviri 500), impersonation testinde operatör yetkisi, istemci gizli bilgi taraması için çeviri anahtarları (yerel tarama 0 bulgu).
- Kalan: `A_tenant_role_is_published...` (base'de de kırmızı; 63c82dd0 ile neden görünecek), repo gizli bilgi taraması insan pini (`POSEIDON_SOURCE_REVIEW_SHA256`).
- Devam: c550fdb9 CI sonucunu oku → `api-gate-part-*` artefaktı + `endpoint-profile-failures.json` → 63c82dd0 ile birlikte tek push → yeşilse docs + bağımsız QA + UAT (`manage.py migrate-local`).
- Kota bekçisi durduruldu; devamda yeniden kur.

## Aktif çalışma (10.12.2026)
- Dal: `feature/local-identity-20261209` (worktree `.runtime/worktrees/local-identity`) — IDENTITY-LOCAL-01, Keycloak kaldırıldı, yerleşik kimlik.
- Yerel kapı geçti (bkz. `docs/phases/IDENTITY-LOCAL-01.md`); sıradaki: PR + CI (PostgreSQL) + bağımsız QA + UAT dağıtımı (`manage.py migrate-local` bir kez).

## Önceki aktif çalışma (18.11.2026)
- Dal: `foundation/s2-integration-20261118`
- Worktree: `.runtime/worktrees/s2-integration-20261118`
- İçerik: PR16 head `32ff1d0` + continuation dalı (141 commit: 17 dil i18n, 15.11 analiz kaynak importu, aktif şirket bağlamı, onboarding blocker) + tema/filo katalog/profil paketi (eski `1af08e5`, şimdi `387b5d4`) + entegrasyon düzeltmeleri.
- PR #16 (main'e) CI 4/4 yeşil, taslak; main korumalı (yalnız PR ile). Kullanıcı birleştirmesi veya `gh` ile `gh pr ready 16 && gh pr merge 16 --merge` gerekiyor. Birleşince bu dal main'e göre PR açılacak (taban main; PR16 commit'leri o zaman diff'ten düşer).

## 18.11.2026 gerçek doğrulama (bu dalda, yerel)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata, 0 uyarı (önce 5 derleme hatası düzeltildi) |
| Domain unit | 773/773 |
| Persistence unit | 75/75 |
| Persistence integration (gerçek PG, model parity dahil) | 89/89 |
| Frontend lint / typecheck / build | geçti |
| Frontend component | 1674/1675; tek hata (async history assert) düzeltildi, dosya 82/82 |
| Python scripts | 585 OK, 11 skip, 0 fail |
| API integration | koşuldu; sonucu aşağıda/CI'da |
| Playwright / genuine signed manifest | NOT RUN |

## Bilinen açıklar / kararlar
- Tema: shadcn preset b3Zheoix4U renk/radius tokenları + açık/koyu/sistem + Zümrüt/Okyanus/Grafit. Tam "theme builder" (kullanıcının kendi renk/radius/font seçtiği editör) YOK; Oxanium/Geist/Phosphor geçişi yapılmadı. Sıradaki UI işi olarak planlandı.
- RegulatoryProfile'da iki "Kayıtlı kaynak bağlamı" bloğu var (HEAD aside + ProfileSourceSummary); birleştirilecek.
- Sidebar tamamen tokenlara geçirildi; kontrast ölçümü yapılmadı.
- Codex otomasyonları (Poseidon-HourlyQuota/MetadataMonitor/ProductBatch/ProductReview) 18.11'de devre dışı bırakıldı.

## CI durumu — PR #17 (bu dal → main)
- PR #16 18.11.2026'da birleşti (merge `e2e1200`).
- PR #17 açık. İlk push+PR koşuları aynı iki adımda kırmızıydı (deterministik):
  1. `frontend-and-browser / Real API browser smoke`: i18n JSON import attribute, `import.meta.glob` ve describe içi `test.use({trace})` → `9b25dc1` ile düzeltildi (yerelde `playwright test --list` 116 test yüklüyor). Sonucu CI'da kontrol et.
  - 18.11 akşam: `b92249e` sonrası frontend-and-browser YEŞİL; tek kırmızı secret scan. 10 bulgunun tamamı önceden incelenmiş fingerprint'lerle aynı (YOUR_… placeholder'lar, secrets.token_urlsafe lab değerleri); yazar paketi + bağımsız alt-ajan incelemesi 10/10 APPROVE. Kayıt/pin adımı izin sisteminde AI'a kapalı; kullanıcı `approve-secret-review.ps1` (scratchpad) çalıştıracak. Çalıştıysa `files-source-exceptions.json` 178 kayıt ve repo değişkeni 178 pin olur — bunu doğrula, CI'yı izle.
  2. `persistence-and-security / Scan every tracked repository input`: 10 bulgu (8'i `docs/sources/2026-11-15/` metin kopyalarındaki analiz dokümanı örnek DB şifreleri, 2'si `scripts/oidc_lab.py:148,172` çalışma anında üretilen lab şifreleri). **İNSAN ONAYI GEREKİR.** İstisna sadece bağımsız inceleme + korumalı `vars.POSEIDON_SOURCE_REVIEW_SHA256` pini ile geçer (`docs/security/source-review-v2.md`). AI kendi istisnasını yazıp onaylayamaz (izin sistemi de engelliyor). Bu adım için push döngüsüne GİRME; kullanıcı kararını bekle. Diğer kırmızı adımlar için CI protokolü geçerli.

## Sıradaki iş (öncelik sırası)
1. PR #17 CI: browser smoke sonucunu oku; kırmızıysa protokole göre teşhis et. Secret scan kullanıcı onayını bekliyor.
2. THEME-BUILDER-01: uygulama içi tema düzenleyici (shadcn/create benzeri: taban renk, vurgu, radius, mod; canlı önizleme; tarayıcıya kaydet; preset paylaşımı) + component testleri.
3. 15.11 planı dalga 0–1: DEV-020 / T-S2-001 (59.01+52.01 LegalEntity/Vessel sahipliği), ardından DEV-021/022 kabuk-menü, DEV-023/024 Today/Why, DEV-025 erişilebilirlik.
