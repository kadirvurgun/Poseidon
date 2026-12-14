# UAT-DEPLOY-01 — PO test ortamı (tek VPS, sentetik veri) ve geri bildirim döngüsü

Durum: **UAT sunucusunda çalışıyor (ilk deploy 27.11.2026; 04.12.2026 17:17 UTC'den beri ekran dalgaları 1-6, `uat-20261204-73d2e8a`, eski betiklerle elle); bağımsız QA bulgularının düzeltmesi yazıldı, gönderilmedi ve dağıtılmadı (§ "QA sertleştirmesi").** Canonical sayım değişmez (114/121 iş, 932/970 SP). Bu paket ürün işi değil, operasyon altyapısıdır; pilot/UAT kabul kapılarını (DEV-076…079, 095, 096, 121) kapatmaz.

> **Sonraki değişiklik (IDENTITY-LOCAL-01, 10.12.2026):** aşağıda geçen Keycloak (servis, `/auth` yolları, realm, tema, `keycloak` veritabanı yedeği/geri yüklemesi) UAT altyapısından kaldırıldı; POSEIDON kendi kimlik sağlayıcısıdır ve e-postalar Mailpit'e (`/mail/`) gider. Bu rapor o tarihteki durumu ve kanıtı olduğu gibi saklar; güncel işletim: [rehber](../operations/uat-deployment.md).

Dal: `feature/uat-deploy-20261127` (taban `main` ea52ed3f).

## Teslim edilen
- Kaynak: kullanıcı isteği 27.11.2026 (PO'ya test ettirme, gizli repo, issue ile geri bildirim, kapanan issue'larda ortam güncellemesi); kısıt: ücretli GitHub planı yok, Organization yok. Bağlam: [ortam sözleşmesi](../operations/environment-contract.md) (on-prem/self-hosted, aynı imajın terfisi).
- İmajlar: [backend.Dockerfile](../../infra/uat/docker/backend.Dockerfile) (api, migrator; `--locked-mode`), [web.Dockerfile](../../infra/uat/docker/web.Dockerfile) (SPA + Caddy), beyaz liste [.dockerignore](../../.dockerignore).
- Yığın: [compose.uat.yaml](../../infra/uat/compose.uat.yaml): Caddy (TLS, HSTS, `/auth/admin` kapalı), API `Staging` (host portu yok, forwarded headers yalnız Caddy'den), Keycloak 26.8.1 `/auth`, PostgreSQL 18.6 (iç ağ), tek seferlik migrator.
- İşletim: [bootstrap-vps.sh](../../infra/uat/bootstrap-vps.sh), [manage.py](../../infra/uat/manage.py) (sır üretimi, realm, üyelik/menü render, kullanıcı ekleme), [deploy.sh](../../infra/uat/deploy.sh) (yedek → migration → ilk seferde sentetik seed → sağlık → başarısızlıkta önceki imaj), [backup.sh](../../infra/uat/backup.sh).
- CD: [uat-deploy.yml](../../.github/workflows/uat-deploy.yml): yalnız `main` push'unda "Application foundation" başarılıysa aynı SHA'yı build eder (GHCR), SSH ile deploy eder; [notify_feedback.py](../../infra/uat/notify_feedback.py) `UAT-Fixes: #N` satırlarındaki issue'lara deploy sonrası yorum yazar ve kapatır (rollback/ilk deploy'da duyuru yok).
- Geri bildirim reposu şablonları: [feedback-repo/](../../infra/uat/feedback-repo/) (TR hata/öneri formları, kişisel veri uyarısı).
- Rehber: [uat-deployment.md](../operations/uat-deployment.md).

## Güvenlik/kural notları
- Sırlar yalnız VPS'te üretilir (600), env referansıyla verilir; literal `ClientSecret`/`PartitionKey` yok (test ediliyor).
- `admin`, `po` ve `viewer` profilleri karar/onay/doğrulama yetkilerini **vermez** (bugünkü listede 106) ve bu profiller için atama üretilmez.
- **Onay profilleri (03.12.2026, ürün sahibinin kararı):** adıyla atanan `admin-onay` ve `onay` hesapları bu yetkilerin 98 / 97'sini alır (`onay`: güvenlik askıya alma hariç) ve `manage.py` onlar için `KURGUSAL UAT gorevlendirmesi` kaynaklı gemi bazlı atamalar **üretir** (Kaptan, römorkör kaptanı, başmühendis, veri sahibi, mürettebat kataloğu; 01.06.2027'ye kadar). Bunlarla verilen kararlar sentetiktir; pilot, emniyet, mevzuat veya yayın onayı değildir. 8 yayın kapısı/uzman yetkisi hiçbir profilde açılmaz.
- Seed, migrator'ın `Development` kapısıyla ve yalnız repodaki sentetik dosyayla, ilk deploy'da bir kez çalışır (belgelenmiş UAT istisnası); doğrulanmış kanıt/imza/kimlik bilgisi içermez.

## Doğrulama (gerçek sonuçlar)
| Kontrol | Sonuç |
|---|---|
| `test_uat_deploy` (27.11.2026, ilk teslim) | 10/10 PASS (Windows, yerel); güncel sonuçlar: "QA sertleştirmesi" |
| `bash -n` (4 kabuk betiği) | PASS |
| `docker compose config --quiet` (sahte sırlarla) | PASS |
| Gerçek host (tek VPS, Ubuntu 26.04, Docker 29.1.3/Compose 2.40.3): bootstrap | PASS (UFW 22/80/443, parola SSH kapalı, swap 4G, deploy kullanıcısı) |
| İmaj build (api/migrator/web) host üzerinde, `274701c` | PASS (`uat-20261127-274701c`) |
| Deploy: migration + ilk sentetik seed + demo taslakları + sağlık | PASS (deploy.sh exit 0) |
| Genel HTTPS (Let's Encrypt, adres repoda tutulmaz) | `/health/live` 200, `/app` 200, OIDC discovery issuer eşleşiyor, `/api/v1/auth/login` → Keycloak 302 (PKCE/PAR) |
| Keycloak yönetim konsolu / master realm dışarıdan | 404 / 404 |
| Yedek (`backup.sh`) + gece cron | PASS (poseidon + keycloak dump) |
| Keycloak DB init betiği (yeniden yazım) postgres:18.6 geçici konteyner | PASS (rol kendi DB'sine giriş yaptı) |
| Tarayıcıda insan girişi ve ekran gezintisi | PENDING (kullanıcı) |
| CI repo secret taraması | `b43d30f`: 3 yanlış pozitif (değişken adları) → `7a3d15c7` ile düzeltildi; sonraki koşu `cc3c2d6` 4/4 iş PASS. `feature/uat-hardening` için CI henüz koşmadı |
| Bağımsız QA | `12248ef0` ve ilk düzeltme `2880c0cb`: REJECT. İkinci düzeltme aynı dalda; yeniden QA PENDING |

İlk gerçek kurulumda bulunup düzeltilenler: Docker resmi deposu Ubuntu 26.04'ü desteklemiyor (Ubuntu paketleri), sağlık sondası `AllowedHosts` nedeniyle 400, cron kurulumunun `set -e` ile düşmesi, Caddy'de üst düzey `respond`'un `handle`'dan sonra sıralanması nedeniyle yönetim konsolunun açık kalması.

## Ürün düzeltmeleri ve UI (PO geri bildirimi, 27.11.2026)
- **Menü hatası (ürün kusuru):** sunucu `data-trust-center`, `industry-assurance`, `regulatory-review` öğelerini `review` grubunda gönderiyor, istemci `daily` bekliyordu; rol menüsü yanıtının tamamı reddedilip "Menü kullanılamıyor" gösteriliyordu. İstemci kümesi dışa açık sabit; test sunucu kuralıyla eşitliği denetler.
- **Tam sayfa giriş ekranı:** oturumsuz her `/app` sayfasında `SignInGate`; yalnız açık `authenticated:false` yanıtında gösterilir (kurulum/davet/çevrimdışı/hata/beklenmeyen yanıt sayfayı açar; `/app/help`, `/app/accept-invitation` herkese açık). Sekme başına oturum ipucu sayfa geçişlerindeki giriş ekranı yanıp sönmesini önler; arka plan doğrulaması sürer. Yalnız sunum katmanı: API kimlik doğrulamasını aynen uygular.
- **Çıkış:** başlıkta "Çıkış yap"; iki giriş noktası ortak `submitSignOut` (CSRF form POST) kullanır.
- **Keycloak teması:** `keycloak.v2` üzerine yalnız CSS'ten oluşan `poseidon` teması (TR/EN, mobil).
- Doğrulama (Node 26.13.0 konteyner): typecheck PASS, lint PASS, vitest **236/236 dosya** PASS; akış düzeltmesi sonrası hedefli 12/12 dosya PASS. Giriş ekranı ve Keycloak teması UAT host'ta headless Chromium ile 1400px/504px, TR/EN ekran görüntüsüyle kontrol edildi. CI (`cc3c2d6`): 4/4 iş PASS.

## Dağıtım 04.12.2026: ekran dalgası 1 (`51452a14`, `uat-20261204-51452a1`)
- CI: push 47295242525 ve PR 47295250674 yeşil (PR #61). Birleştirilmedi; UAT dalı doğrudan bu commit'ten derlendi.
- Migration öncesi yedek alındı; `HrDepartments` ve `CrewPlanning` uygulandı. `deploy.sh` sağlık denetimi geçti.
- `state/profiles.json` yedeklendi ve koddan yeniden üretildi (elle değişiklik yoktu): yetki 210 → 224, menü 55 → 91. Üç üyelikte yeni yetkiler yapılandırmada görüldü.
- Dışarıdan: `/app` ve yeni rotalar 200, yeni API uçları oturumsuz 401, API günlüğünde hata satırı yok.
- Yapılmadı: oturum açarak ekran gezintisi. Kişi adları bu ortamda kapalıdır (`CrewIdentityPolicy` tanımlı değil); şirketler taslak durumdadır, İK onaylarından önce etkinleştirilmelidir.

## Dağıtım 04.12.2026: ekran dalgası 2 (`de111e58`, `uat-20261204-de111e5`)
- CI: push 47296828743 ve PR 47296835394 yeşil (PR #62). Birleştirilmedi.
- Yedek alındı, `deploy.sh` sağlık denetimi geçti, yeni migration ve yetki yok (224), menü 91 → 169. API günlüğünde hata satırı yok; yeni rotalar 200, API uçları oturumsuz 401.
- Yapılmadı: oturum açarak ekran gezintisi.

## Dağıtım 04.12.2026 17:17 UTC: ekran dalgaları 1-6 (`73d2e8a9`, `uat-20261204-73d2e8a`)
- Elle, **eski** betiklerle kuruldu: bu paketteki kilit, dosya geri dönüşü, gizli günlük ve sıkı Keycloak yolları bu kurulumda **yoktur**. Migration öncesi yedek `20261204T171649Z`.
- Yapılmadı: oturum açarak ekran gezintisi.

## QA sertleştirmesi (`feature/uat-hardening`, 04.12.2026): yazıldı, dağıtılmadı
| Bulgu | Değişiklik |
|---|---|
| Yeni API başlamazsa geri dönüş çalışmıyordu | `deploy.sh` her adımı korur ve süreyle sınırlar; hata olursa önceki imajlar, betikler, `capabilities.json`, tema, yapılandırma ve `profiles.json` geri gelir, sağlık yeniden denetlenir, sonuç açık yazılır (çıkış 1/3). Sağlık denetimi bozuk veritabanı bağlantısını da görür. |
| Konteyner günlükleri herkese açık Actions günlüğüne yazılıyordu | 600 haklı `logs/deploy-*.log`; dışarıya yalnız yol ve konteyner durumları |
| Elle çalıştırma her ref'i dağıtabiliyordu | `verify_release.py`: `main` üzerinde ve yeşil "Application foundation" push koşusu olan tam SHA; iki yol da buradan geçer. GHCR oturumu hatada da kapanır. |
| `profiles.json` yeni yetkileri almıyordu | Operatör farkları saklanır, her sürümün varsayılanlarına uygulanır; 8 kapalı yetki render'da daima çıkarılır |
| Yedek hataları gizleniyor, geri yükleme canlı veritabanını siliyordu | Geçici ad + yeniden adlandırma, `backup.log`; `restore.sh` yeni veritabanına yükler, istenirse ad değiştirir. **Gerçek sunucuda prova edilmedi.** |
| Kurgusal atamalar UAT dışında kullanılabilirdi | API `Staging/Development/Test` dışında `fictional_appointment_not_allowed` ile durur |
| Keycloak yolları ve `trusted_proxies` fazla genişti | Yalnız `/auth/realms/poseidon/*` ve `/auth/resources/*`; `trusted_proxies` kaldırıldı |
| Geçici parola süreç argümanındaydı | Standart girdiyle verilir; `add-user` tekrarlanabilir, `reset-password` eklendi; dizin hakları 700 |
| Yeniden QA (`2880c0cb`): kopan SSH oturumu geri dönüşü durduruyordu | Çıktı artık betiği durduramaz; okuyanı olmayan çıktıyla test edilir, beklenmeyen bitiş de geri dönüş yapar |
| Yarıda kesilen deploy'dan sonra karışık set "önceki" sayılıyordu | `state/deploying` işareti; son çalışan set korunur |
| Kilit yoktu | `state/lock`: `deploy.sh`, `restore.sh`, `manage.py`; yükleme koşuya özel dizine yapılır |
| `admin` ve `po` üç karar yetkisini alıyordu | Yürürlüğe alma ve güvenlik askıya alma karar yetkisidir; test API'nin kendi listesiyle karşılaştırır |
| Eski bir yeşil koşu yeniden çalıştırılınca sürüm geri gidebilirdi | Otomatik koşuda `older_than_deployed` ile reddedilir |

Doğrulama (yerel, Windows): `test_uat_host_scripts` 30 testin 29.u geçti, 1.i atlandı ve `test_uat_deploy` 26/26 (sahte `docker`/`curl`/`flock`/Keycloak ile; gerçek kilit testi yalnız Linux'ta çalışır, CI bekliyor); Release build 0 uyarı; API testleri (Integration hariç) 653/653. Caddy yol kuralları resmi 2.10.2 ikilisiyle yerelde denendi (giriş, parola değişikliği, çıkış, keşif, tema açık; `/auth`, yönetim, master, health, metrics 404). Yapılmayanlar: gerçek Docker/Keycloak ile koşu, dağıtım, geri yükleme provası, CI, bağımsız QA.

## Bilinen sınırlar / açık
- Güvenlik (ayrıntı ve geçiş yolu: [rehber §5](../operations/uat-deployment.md)): API veritabanı süper kullanıcısını kullanır; deploy anahtarı root'a eşittir; CSP yok; sunucu ayrıntıları Git geçmişinde herkese açıktır; taban imajlar digest ile sabit değildir; Keycloak bootstrap yöneticisi ikinci faktörsüzdür.
- Ekranda "sentetik karar" uyarısı yok; ürün paketi gerekir (rehber, "Onay testi").
- Dosya özellikleri (S3+ClamAV yok), içe aktarma commit'i (Development dışında 503), `CrewProfilePolicy` anahtarı, davet e-postası. Gizli repo için self-hosted runner geçişi ayrı PR.

## Sonraki adım
Bağımsız QA ve yeşil CI → `main` → rehber §6'daki elle adımlar (özellikle `uat` ortamını yalnız `main` dalına açmak) → ilk `incoming/` deploy'u → geri yükleme provası.
