# UAT ortamı — kurulum ve işletim (UAT-DEPLOY-01)

Tek VPS üzerinde, **yalnız sentetik veriyle** çalışan PO test ortamı. Bu ortam pilot, PROD veya [ortam sözleşmesindeki](environment-contract.md) yetkili UAT ataması değildir. Burada yapılan testler pilot onayı, emniyet/mevzuat onayı veya yayın kararı yerine geçmez.

```
PO tarayıcı ──HTTPS──► VPS: Caddy (TLS, SPA) ─► API (.NET, Staging; yerleşik kimlik) ─► PostgreSQL 18
                                   └─► /mail ─► Mailpit (yalnız UAT posta yakalayıcı, API ad alanında)
main'e merge → "Application foundation" yeşil → UAT deploy: imaj build (GHCR) → SSH → deploy.sh
                                                       └→ "UAT-Fixes: #N" issue'larına yorum + kapatma
```

Dosyalar: [infra/uat/](../../infra/uat/) · Workflow: [uat-deploy.yml](../../.github/workflows/uat-deploy.yml)

## Bilinen sınırlar (ilk sürüm)

| Konu | Durum |
|---|---|
| Dosya yükleme/indirme (belge, fotoğraf, sertifika PDF) | PO-UAT2 (07.12.2026) ile açıldı: MinIO (S3, versioning açık) + ClamAV 1.5.4. Ayrıntı: "Kanıt dosyaları (S3 + ClamAV)" bölümü. |
| Excel içe aktarma onayı (commit) | API `Development/Test` dışında 503 döner (kod kuralı). |
| Mürettebat politikaları ve kişisel alanlar | UAT4 (07.12.2026): `manage.py render` dört mürettebat politikasını **KURGUSAL UAT ayarı** olarak yazar, `manage.py crew-secrets` anahtarı bir kez üretir. Ayrıntı: "Mürettebat politikaları (KURGUSAL)" bölümü. Şirket kararı veya onaylı katalog değildir. |
| Römorkör (Tug) | *Synthetic Tug A* (DEMO-TUG) UAT kullanıcılarının kiracısındadır (03.12.2026'da veritabanında doğrulandı). Veri demo düzeyindedir. |
| Karar/onay/doğrulama yetkileri | `admin`, `po`, `viewer` profillerinde **yok** (bugünkü listede 106 yetki; sayı sürümle değişir). Yalnız adıyla atanan `admin-onay` / `onay` hesaplarında 98 / 97'si açıktır. Pilot/UAT yayın kapıları ve mevzuat uzman hükümleri (8 yetki) hiçbir profilde yoktur. Bkz. "Onay testi". |
| Kayda özel görevlendirmeler | Günlük rapor incelemesi, sertifika beyanı ve kanıt doğrulama tam kayıt kimliğine atama ister; `manage.py` bunları oluşturmaz, bu adımlar kapalı kalır. |
| Kimlik | IDENTITY-LOCAL-01 (10.12.2026): POSEIDON kendi kimlik sağlayıcısıdır (parola, MFA, e-posta doğrulama/sıfırlama, dış sağlayıcılar). **Keycloak yoktur**; `/auth` yolu kaldırıldı. Hesaplar ve parola özetleri POSEIDON veritabanındadır. Ayrıntı: "Yerel kimlik ve posta kutusu". |
| E-posta (davet, doğrulama, parola sıfırlama) | Açık, fakat **yalnız Mailpit'e** gider: her ileti sunucuda yakalanır, hiçbiri dışarı çıkmaz. Okumak için `https://uat.ALANADI/mail/` (kendi parolasıyla korunur). |
| Kiracı kipi | UAT **tek kiracılı** (SingleTenant, on-prem gibi) çalışır: giriş kurum kodu istemez, varsayılan kiracı `DEMO-A`. Çok kiracılı kip (MultiTenant) bir platform ayarıdır (`Platform:TenancyMode`); UAT'de açılmaz. |
| "Sentetik karar" uyarısı | Üründe ortam geneli bir uyarı şeridi **yok**; kararların sentetik olduğu ekranda görünmez. Bkz. "Onay testi". |

## 1. Tek seferlik kurulum

### 1.1 Sunucu ve alan adı
- VPS: Ubuntu 24.04, yalnız UAT için 2 vCPU / 8 GB. **Bu sunucuya CI runner kurulmaz** (§7).
- DNS: `uat.<alanadiniz>` için **A kaydı** → VPS IP. Tek kayıt yeterli (posta kutusu aynı adreste `/mail` altında).

### 1.2 Deploy anahtarı (yalnız GitHub Actions için)
Kendi bilgisayarınızda:
```powershell
ssh-keygen -t ed25519 -N '""' -C poseidon-uat-deploy -f $HOME\.ssh\poseidon_uat_deploy
```

### 1.3 Sunucuyu hazırla (root ile, bir kez)
AWS EC2'de root ile giriş yoktur: aşağıdaki komutlarda `root@VPS_IP` yerine `ubuntu@VPS_IP` kullanın, `-i <indirilen .pem>` ekleyin ve betikleri `sudo` ile çalıştırın. Güvenlik grubunda SSH kaynağı GitHub Actions için `0.0.0.0/0` olmalıdır (giriş yalnız anahtarla). Alan adı yoksa `poseidon.<ip-tireli>.sslip.io` (ör. `poseidon.203-0-113-10.sslip.io`) kullanılabilir. Gerçek adresi bu herkese açık repoya yazmayın.

```powershell
scp infra/uat/bootstrap-vps.sh infra/uat/manage.py root@VPS_IP:/root/
ssh root@VPS_IP "bash /root/bootstrap-vps.sh '$(Get-Content $HOME\.ssh\poseidon_uat_deploy.pub)'"
```
Betik: güncellemeler, otomatik güvenlik yaması, 4 GB swap, UFW (22/80/443), parola ile SSH kapalı, fail2ban, Docker, `deploy` kullanıcısı, `/opt/poseidon-uat`.

### 1.4 Ortam sırlarını üret (bir kez)
```powershell
ssh root@VPS_IP "install -o deploy -g deploy -m 750 /root/manage.py /opt/poseidon-uat/manage.py && su - deploy -c 'cd /opt/poseidon-uat && python3 manage.py init --domain uat.ALANADI'"
```
Rastgele veritabanı ve rate-limit sırları yalnız sunucuda (`/opt/poseidon-uat/secrets`) oluşur; hiçbiri ekrana yazılmaz, repoya girmez. Dosya hakları: `.env`, `secrets/*.env` ve `state/*` 600. `secrets/postgres-password` 644'tür, çünkü onu postgres konteynerinin kullanıcısı okur; bulunduğu `secrets/` dizini 700 olduğundan sunucudaki başka kullanıcı erişemez. `manage.py render` dizin haklarını her deploy'da yeniden kurar. `init` ikinci kez çalışmaz (sırlar döndürülmez).

### 1.5 GitHub ayarları
Repo → Settings → Environments → **New environment: `uat`**
- Secrets:
  - `UAT_SSH_KEY`: `poseidon_uat_deploy` dosyasının (uzantısız, özel anahtar) içeriği
  - `UAT_SSH_KNOWN_HOSTS`: `ssh-keyscan -t ed25519 VPS_IP` çıktısı
  - `UAT_FEEDBACK_TOKEN`: geri bildirim reposu için fine-grained PAT (Issues: Read & write; isteğe bağlı kod reposunda Pull requests: Read)
- **Deployment branches and tags → Selected branches → yalnız `main`.** Bu kural zorunludur: iş akışı dosyası bir dalda değiştirilebilir; `uat` sırlarını o dala kapatan tek şey bu ayardır.
- Variables:
  - `UAT_HOST`: VPS IP veya alan adı
  - `UAT_FEEDBACK_REPO`: `kadirvurgun/Poseidon-UAT`
  - `UAT_BUILD_RUNNER` (isteğe bağlı): imaj build'i self-hosted runner'da yapmak için ör. `self-hosted`. O runner UAT sunucusunda **olamaz** (§7): build işi `packages: write` taşır ve UAT'nin çektiği imajları yazar.

### 1.6 İlk deploy ve kullanıcılar
Actions → **UAT deploy** → Run workflow (ref: `main`). İlk deploy migration + sentetik seed + KURGUSAL demo taslaklarını yükler (karar, doğrulama, imza veya kimlik bilgisi içermez).

Sonra sunucuda:
```bash
su - deploy -c 'cd /opt/poseidon-uat && python3 manage.py add-user kadir --profile admin'
su - deploy -c 'cd /opt/poseidon-uat && python3 manage.py add-user po.ad --profile po --email po.ad@example.invalid --display-name "Ad Soyad"'
```
İlk yönetici de böyle açılır: ilk `add-user ... --profile admin` (sunucuda, `deploy` kullanıcısıyla). Seed hiçbir kimlik bilgisi veya parola içermez.

`add-user` hesabı açtıktan sonra kullanıcıyı veritabanına devreder (`adopt-users`, bkz. 1.6b): bundan sonra rolü, yetkileri, şirketi ve durumu ekrandan yönetilir.

Her komut **bir kez** geçici parola yazar; ilk girişte değiştirilmesi zorunludur. Parola migrator imajının operatör komutuna (`identity set-password ... --must-change`) yalnız standart girdiden verilir; sunucuda süreç argümanı olarak görünmez. `--email` verilmezse adres `<kullanici>@uat.invalid` olur (her ileti Mailpit'te kalır). `add-user` yarıda kalırsa aynı komutu yeniden çalıştırın: biten adımlar korunur, parola en son verilir. Tamamlanmış bir hesapta tekrar çalıştırmak parolayı değiştirmez; yeni geçici parola için `python3 manage.py reset-password <kullanici>`. Parolayı PO'ya e-posta dışı güvenli bir kanaldan iletin.

### 1.6a Yerel kimlik ve posta kutusu (IDENTITY-LOCAL-01, 10.12.2026)

| Parça | Nasıl |
|---|---|
| Kimlik | API'nin yerleşik kimliği. Oturum veren `urn:poseidon:local`; `manage.py render` her hesabın üyeliğini `Issuer = urn:poseidon:local`, `Subject = actorId` ile yazar. `Authentication:Oidc` altında yalnız `Memberships` vardır (dış otorite, istemci veya istemci sırrı yok). |
| Kiracı | `Platform: {TenancyMode: SingleTenant, DefaultTenantCode: DEMO-A}`. Çok kiracılı kip platform operatörünün ayarıdır; UAT'de kullanılmaz. |
| Posta | `InvitationDelivery`: `Enabled`, `SmtpHost 127.0.0.1`, `SmtpPort 1025`, `Security None`, `From poseidon-uat@ALANADI`, `PublicBaseUrl https://ALANADI`. API `Security=None`'ı yalnız loopback adreste kabul eder; Mailpit API konteynerinin ağ ad alanında (`network_mode: service:api`, clamav gibi) dinlediği için bu kural gevşetilmedi. Davetler ve kimlik e-postaları (doğrulama, parola sıfırlama) aynı yoldan gider. |
| Süre hatırlatmaları (NP-03) | Ayar gerekmez: onaylı kural varsa kontrol kendiliğinden çalışır. İsteğe bağlı `DueNotices`: `Enabled` (varsayılan `true`; `false` kontrolü durdurur ve ekran bunu söyler), `EvaluateSeconds` (varsayılan 900, 30-86400). E-posta `InvitationDelivery` SMTP ayarını kullanır; ayar yoksa teslim durumu `NOT_CONFIGURED` olur, uygulama içi hatırlatma çalışır. |
| Mailpit | `axllent/mailpit:v1.34.1@sha256:1c0b…`, 128 MB, veri `mailpit-data` biriminde, en çok 1000 ileti. SMTP yalnız `127.0.0.1:1025`; arayüz Caddy üzerinden `https://ALANADI/mail/`. Arayüz kendi temel kimlik doğrulamasıyla korunur (`secrets/mail.env`, `MP_UI_AUTH=uat:<parola>`). Yeni bir API konteyneri oluşunca deploy Mailpit'i de yeniden oluşturur. **Yalnız sentetik UAT:** hiçbir ileti sunucudan çıkmaz. |
| Posta kutusu parolası | `python3 manage.py mail-secrets` dosyayı **bir kez** üretir (600); deploy her seferinde çalıştırır, var olana dokunmaz. Parola yalnız oluşturulduğu anda ve yalnız bir terminale yazılır; deploy'un ürettiği ilk parola günlüğe yazılmaz, sunucuda `secrets/mail.env` içinden okunur. Yeni parola: `python3 manage.py mail-secrets --rotate` (bir kez gösterir, Mailpit'i yeniden oluşturur). Kullanıcı adı `uat`. |

### 1.6b Kullanıcılar ekrandan yönetilir (IDENTITY-ADOPT, 13.12.2026)

Ürün sahibinin isteği: "Keycloak çıksın, normal ekrandan tüm kullanıcı, rol, yetki, şirketleri yöneteyim." Kullanıcılar, roller (rol paketleri), tek tek yetkiler, şirket, gemi kapsamı, askıya alma, parola sıfırlama ve e-posta **Ayarlar › Organizasyon › Şirketler ve kullanıcılar** ekranından yönetilir.

| Adım | Ne olur |
|---|---|
| `python3 manage.py adopt-users` | `state/users.json`'daki, henüz devredilmemiş her kullanıcının üyeliği migrator'ın operatör komutuna (`identity adopt-configured DEMO-A`) **standart girdiden** verilir (sır içermez). Komut veritabanına, ekranın davet yolunun yazdığı kayıtların aynısını yazar: hesap (kimliği = `actorId`, değişmez), üyelik, değiştirilemez yetki sürümü 1, kabul edilmiş davet. Tümü denetim kaydıyla `system:operator-cli` adına yazılır. Yetkiler, kiracı geneli okuma/yönetme, şirket ve gemi kapsamı aynen korunur; rol paketi yapılandırılmış yetkilerin içinde kalan en yakın pakettir (üye yöneticisinde `tenant-admin`). `admin-onay` hesabının yapılandırmadaki `SystemAdministrator` anahtarı veritabanında `system-admin` rol paketine dönüşür (aynı yetkiler; anahtar yapılandırmadan kalkar). |
| Sıra | 1) Yapılandırma her kullanıcıyı listelemeye ve yönetmeye devam eder. 2) Veritabanı yazılır. 3) Yalnız migrator'ın onayladığı kullanıcılar `users.json`'da `"managed": "database"` olarak işaretlenir ve `render` onları artık `Authentication:Oidc:Memberships`'e yazmaz. 4) API yeniden başlar; veritabanı yetkisi geçerli olur. Böylece hiçbir anda yöneticisiz kalınmaz. 2. adımda hata olursa yapılandırma hiç değişmez; komutu tekrar çalıştırmak güvenlidir (devredilmiş kullanıcı "already adopted" olur, ikinci kez yazılmaz). |
| Onay hesapları | `onay` / `admin-onay` hesapları da devredilir (ör. `esra`, `kadir`, `esra.onay`). KURGUSAL görevlendirmeleri (kaptan, römorkör kaptanı, mürettebat, veri sahibi, katalog) yetki değildir ve ekrandan verilmez: `render` bunları `Authentication:Oidc:AppointmentOverlays` altına **yalnız görev verisi** olarak yazar (yetki, kapsam, rol referansı, şirket ve `SystemAdministrator` yok; olursa API açılmaz). Bu kayıt kimlik kaynağı değildir: girişi, yetkiyi ve ekrandaki yönetimi veritabanı belirler; üyelik askıya alınır veya kaldırılırsa görevler kullanılamaz. Her görev, veritabanı yetkisinin rol paketlerinden birinin rol kimliğini taşır (öncelik `system-admin`, sonra `tenant-admin`); her `adopt-users` çalışması bunu güncel yetkiden yeniler. Ekranda rol paketleri değiştirilirse sunucuda `python3 manage.py adopt-users` bir kez çalıştırılmalıdır. Rol paketi kalmayan hesabın görevleri yazılmaz. |
| Devredilemeyenler | Hizmet (insan olmayan) kimlikleri, uygun rol paketi olmayanlar ve başka yayıncıdan kimlikler yapılandırmada kalır; ekranda **"Operatör yapılandırması"** rozetiyle listelenir. |
| Sonrası | Devredilmiş kullanıcıda `set-profile` reddedilir (`managed_on_screen`): değişiklik ekrandan yapılır. `reset-password` her kullanıcı için çalışmaya devam eder. `list-users` her kullanıcının nereden yönetildiğini gösterir (`screen` / `configuration`). |
| Acil erişim | Yapılandırmaya kalıcı bir "break-glass" üyelik **yazılmaz**. Tüm yöneticiler kaybolursa sunucuda `python3 manage.py add-user <yeni-ad> --profile admin` yeni bir yönetici açar ve aynı yoldan devreder. |
| Ekranda ad | Kişi kaydına bağlı olmayan hesap, kimlik bilgilerini okuma yetkisi (`identity.account.read`) olan yöneticiye giriş e-postasıyla gösterilir ("Kişi kaydı bağlı değil" yerine). Operatör komutunun yazdığı yetki sürümünde "Veren: Operatör komutu (yapılandırmadan devralındı)" yazar. |
| Menü | Veritabanı üyeliğinin rol bağlamı rol paketidir; `render` her rol paketi için "… (UAT tüm menüler)" menü merceğini de yazar (`UAT-NAVIGATION-v3`). |

### 1.6c İlk hesap-kişi bağları: operatör önyüklemesi (NP-02 emniyet QA7, 21.12.2026)

İkinci kişi gereken her adım (RELEASE ve GO'yu besleyenler) hesabın onaylı bir kişi bağı olmasını ister; bağı API'de yalnız kendisi etkin bağlı, önerenden farklı bir kişi onaylar. Hiç bağı olmayan bir kiracı bu yüzden kendi başına başlayamaz. İlk bağlar migrator'ın operatör komutuyla onaylanır:

| Adım | Ne olur |
|---|---|
| 1. Öneri (kiracı) | İK hesabı A, B hesabının bağını; İK hesabı B, A hesabının bağını ekrandan / `POST /api/v1/hr/person-accounts` ile önerir (her zamanki yol; istihdam etkin olmalı). Hesap kendi bağını öneremez. |
| 2. Kimlik kontrolü (operatör) | Adı belli bir platform operatörü (kiracı hesabı değil) kişinin kimliğini istihdam kaydıyla yüz yüze / güvenli kanaldan doğrular. Gerekçeye belge numarası veya kişisel veri **yazılmaz** (ör. "Kimlik istihdam kaydıyla yüz yüze karşılaştırıldı"). |
| 3. Onay (sunucuda) | `POSEIDON_BOOTSTRAP_REASON="<en az 20 karakter gerekçe>" dotnet Poseidon.DbMigrator.dll hr-link-bootstrap <kiracı-kodu> <önerilen-bağ-id> <operatör-adı>` (gerekçe ortam değişkeninden veya standart girdiden; süreç argümanı değil). Operatör adı 3-64 karakter `a-z 0-9 . - _`, harfle başlar, GUID olamaz. Bağ `ApprovedBy = platform-operator:<ad>` ile etkin olur; İK durum değişikliği gerekçeyi `OPERATOR_BOOTSTRAP_IDENTITY_CHECK:` önekiyle saklar; denetim kaydı `platform-operator:<ad>` adına yazılır. SERIALIZABLE tek işlem; çakışmada hiçbir şey yazılmaz, yeniden çalıştırılır. |
| Sınırlar | Kiracıda API ile onaylanmış (etkin veya bitmiş) tek bir bağ varsa komut reddeder (`bootstrap_closed`). Operatör en çok **2** bağ onaylar (`bootstrap_cap_reached`). Bundan sonra her bağ API'deki onaydan (`ApprovalRefusal`) geçer: A'nın önerdiğini B onaylar. |
| İnsan hesap (QA8) | Bağlanan hesap, API'deki gibi bir insan hesabı olmalı: yönetici tarafından açılmış, `Human` türünde, daveti kabul edilmiş ve tek etkin üyeliği olan veritabanı hesabı. Yalnız operatör yapılandırmasında duran hesap reddedilir (`human_account_required`); önce `identity adopt-configured` ile benimsenir. Hesabın sahibinin o çalışan olduğu yazılımla kanıtlanmaz: bu, operatörün 2. adımdaki kimlik kontrolüne güvenilen artık risktir. |

### 1.6d Karar veren UAT hesapları: gemi düzenleme yetkisi ve kişi bağı (SEC-HARDENING-20261225 QA M4)

Güvenlik sertleştirmesinden sonra karar rotaları (PTW onay/iade/ret/kapanış ve izolasyon doğrulama, MoC inceleme/onay, drydock doğrulama, SIMOPS kararı, risk değerlendirmesi ve gözden geçirmesi, emniyet olayı triage/inceleme/kapanış/doğrulama, industry assurance içe aktarma ve kararı) **gemi düzenleme yetkisi** ister: `directory.write` ve kiracı genelinde yönetim ya da o gemide düzenleme (`CanEdit`) kapsamı. Okuma ekranları değişmedi; yetkisi olmayan hesapta karar düğmeleri gizlenir, API 403 verir.

| Hesap türü | Ne yapılır |
|---|---|
| Yapılandırma profilleri | `admin`, `po`, `admin-onay`, `onay` kiracı genelinde yönetir (`TenantWideManage`); ek işlem gerekmez. Operatör `profiles.json`'da yönetim profili olmayan bir profile (`viewer`, `proje`) karar yetkisi eklerse `render` o profile KURGUSAL filonun her gemisinde `CanEdit` kapsamı yazar (`decision_vessel_grants`); profilde `directory.write` yoksa render uyarır, kararlar yine 403 olur. `viewer` ve `proje` varsayılan olarak yalnız okur. |
| Ekrandan yönetilen (devredilmiş) hesaplar | Yetki veritabanındadır. **Ayarlar › Organizasyon › Şirketler ve kullanıcılar** ekranında karar veren test hesabına kiracı genelinde yönetim veya karar vereceği gemilerde düzenleme kapsamı verilir (her zamanki yetki sürümü ve denetim kaydıyla). |

**Kişi bağı (operatör adımı).** İkinci kişi gerektiren kararlar (römorkör hazırlık GO, çekme brifingi yayını, arıza kapanışı, çalışma/dinlenme ve vardiya onayları, mürettebat düzeltme talebi ve belge incelemesi vb.) karar veren hesabın **onaylı, etkin bir hesap-kişi bağı** olmasını ister; yoksa API `person_link_required_to_decide` veya `reviewer_person_required` döner. Bu bağ "bu hesabı bu kişi kullanıyor" kimlik beyanıdır; bu yüzden seed, `render` veya `adopt-users` bağı **otomatik oluşturmaz** ve oluşturmamalıdır (AGENTS.md: doğrulanmış kanıt/imza üretilmez). UAT'de her karar veren test hesabı ürünün kendi akışıyla bir KURGUSAL kişi kaydına bağlanır:

1. KURGUSAL kişi kaydı ve etkin istihdam: İK ekranında (Personel) her test hesabı için ayrı bir kişi kaydı ve etkin istihdam olmalıdır (sentetik seed'deki kişiler kullanılabilir). Bir kişiye yalnız bir test hesabı bağlanır; iki hesap aynı kişiye bağlanırsa görevler ayrılığı denetimleri onları tek kişi sayar.
2. Öneri: İK yetkili bir hesap, kişi kartından / `POST /api/v1/hr/person-accounts` ile hesap-kişi bağını önerir. Hesap kendi bağını öneremez.
3. Onay: Bağı, önerenden farklı ve kendisi etkin bağlı başka bir hesap onaylar (her zamanki API yolu, denetim kaydıyla).
4. Kiracıda henüz hiç onaylı bağ yoksa ilk iki bağ §1.6c'deki `hr-link-bootstrap` operatör komutuyla onaylanır. UAT'de 2. adımdaki kimlik kontrolü, test hesabının test ekibinden hangi kişiye teslim edildiğinin adı belli operatör tarafından teyididir; gerekçeye kişisel veri yazılmaz.

Bağlar kurulana kadar ilgili kararlar 409/422 ile durur; bu bir regresyon değil, kasıtlı sertleştirmedir.

### 1.7 Geri bildirim reposu
```powershell
gh repo create kadirvurgun/Poseidon-UAT --private --description "POSEIDON UAT geri bildirim"
# infra/uat/feedback-repo/ içeriğini (README.md + .github/ISSUE_TEMPLATE) bu repoya kopyalayıp push edin
gh label create hata --repo kadirvurgun/Poseidon-UAT --color d73a4a
gh label create oneri --repo kadirvurgun/Poseidon-UAT --color 0e8a16
gh label create uat --repo kadirvurgun/Poseidon-UAT --color 1d76db
gh api -X PUT repos/kadirvurgun/Poseidon-UAT/collaborators/PO_GITHUB_KULLANICI -f permission=push
```
PO yalnız bu repoya eklenir; kod reposuna erişimi olmaz. README'deki `UAT_ALAN_ADI` yerine gerçek adresi yazın.

## 2. Günlük akış

1. PO, `Poseidon-UAT` reposunda "Hata bildirimi" / "Öneri" açar.
2. Düzeltme PR'ının açıklamasına veya commit mesajına satır eklenir: `UAT-Fixes: #12` (birden çok: `UAT-Fixes: #12, #15`). `Fixes`/`Closes` **kullanılmaz**: GitHub issue'yu merge anında, ortam güncellenmeden kapatır.
3. PR → `main` merge → "Application foundation" yeşil → **UAT deploy** otomatik çalışır. Otomatik ve elle çalıştırma aynı denetimden geçer (`infra/uat/verify_release.py`): commit `main` üzerinde olmalı ve tam o SHA için `main`'de başarılı bir "Application foundation" push koşusu bulunmalıdır. Dal, etiket veya kısa SHA kabul edilmez; denetimi atlayan bir seçenek yoktur.
4. Deploy sağlıklı biterse bot ilgili issue'lara "UAT ortamında yayında: sürüm `uat-YYYYMMDD-abc1234`" yazar ve kapatır. PO tekrar dener; sorun sürerse Reopen.
5. Sürüm: `https://uat.ALANADI/version.txt`.

## Onay testi (yalnız sentetik UAT)

Ürün sahibinin kararıyla (03.12.2026) onay/doğrulama/kapatma akışları UAT'de iki hesapla denenebilir: kaydı biri girer, diğeri onaylar (sistem kendi işini onaylatmaz).

```bash
python3 manage.py set-profile <kullanici> --profile admin-onay   # admin + onay yetkileri
python3 manage.py add-user <kullanici>.onay --profile onay       # ikinci hesap (üyelik yönetimi yok)
```
| Profil | İçerik |
|---|---|
| `admin-onay` | `admin` + 8 kapalı yetki dışındaki tüm karar/onay/doğrulama yetkileri + kurgusal görevlendirmeler |
| `onay` | `po` + aynı onay yetkileri + kurgusal görevlendirmeler; üyelik yönetimi yok (veri sahibi onayı için şart), güvenlik askıya alma (`membership.security.suspend`) da yok |

API'nin karar saydığı her yetki (`MembershipGrantPolicy.IsDecisionAuthority` ve İK karar listesi) `admin`, `po` ve `viewer` dışındadır; bir test iki listeyi karşılaştırır. Bu yüzden `integration.run.activate`, `hr.contract.activate` ve `membership.security.suspend` artık `admin`'de değildir. Bir bağlantıyı veya sözleşmeyi `admin` hazırlar, `admin-onay` onaylar ve yürürlüğe alır.

Hiçbir profilde açılmayan 8 yetki: `pilot.gate.decide`, `pilot.program.decide`, `pilot.program.triage`, `uat.attest`, `uat.threshold.record`, `regulatory.review.verdict`, `regulatory.qualify`, `regulatory.facts.attest`. Elle eklenseler bile `render` bunları çıkarır.

Bu profiller *Synthetic Ship A* ve *Synthetic Tug A* için `KURGUSAL UAT gorevlendirmesi` kaynaklı Kaptan, römorkör kaptanı, başmühendis ve veri sahibi atamaları alır (01.06.2027'ye kadar). Buradaki hiçbir onay pilot, emniyet, mevzuat veya yayın onayı değildir.

**UAT dışında kullanılamaz:** bir üyelikte `KURGUSAL` işareti varsa API yalnız `Staging`, `Development` ve `Test` ortamlarında başlar; `Production` (ortam adı verilmemişse varsayılan) veya bilinmeyen bir adda `fictional_appointment_not_allowed` ile durur.

**Ekranda uyarı (yapılmadı):** ürün ortam geneli bir uyarı şeridi içermez. Önerilen yol: API, üyeliklerde bu işareti bulduğunda oturum yanıtına `syntheticDecisions: true` ekler; uygulama çerçevesi her sayfanın üstünde kapatılamayan "Sentetik test ortamı: buradaki onaylar gerçek karar değildir" satırını gösterir. Sözleşme, 17 dil ve arayüz değişikliği gerektirdiği için ayrı ürün paketidir. O zamana kadar bu bilgiyi test kullanıcılarına giriş bilgileriyle birlikte yazılı verin.

## 3. İşletim

| İş | Komut (sunucuda, `deploy` kullanıcısıyla, `/opt/poseidon-uat`) |
|---|---|
| Durum | `POSEIDON_TAG=$(cat deployed-tag) docker compose -f compose.uat.yaml ps` |
| Loglar | `POSEIDON_TAG=$(cat deployed-tag) docker compose -f compose.uat.yaml logs --tail 200 api` |
| Kullanıcılar | Ekran: Ayarlar › Organizasyon › Şirketler ve kullanıcılar. Sunucu: `python3 manage.py list-users` / `add-user` / `adopt-users` / `reset-password` (`set-profile` yalnız yapılandırmada kalan hesaplar için) |
| Posta kutusu | `https://uat.ALANADI/mail/` (kullanıcı `uat`); yeni parola `python3 manage.py mail-secrets --rotate` |
| Elle yedek | `bash backup.sh manual` (gece 02:30 UTC otomatik; deploy öncesi `pre-<tag>`; 14 gün) |
| Gece yedeğinin sonucu | `tail backup.log`; `backup FAILED`, `offsite FAILED` veya `WARNING backup_unencrypted` satırı ya da iki günden eski son yedek bir sorundur |
| Yedek şifreli mi? | `cat backups/encryption-status` (`age-x25519` veya `unencrypted`); bkz. §3 "Şifreli ve sunucu dışı yedek" |
| Başarısız deploy ayrıntısı | `logs/deploy-<zaman>-<tag>.log` (600, 30 gün); Actions günlüğü herkese açık olduğundan oraya yalnız dosya yolu ve konteyner durumları yazılır |
| Deploy geçmişi | `cat deploy-history.log` |

### Kanıt dosyaları (S3 + ClamAV) — PO-UAT2, 07.12.2026

API dosyayı yalnız şu koşullarla kabul eder (`SecureFileSettings.Ready`): `Development` dışında HTTPS ve loopback olmayan bir S3 uç noktası, versioning'i açık kova, ve aynı konteynerde `127.0.0.1` üzerinden erişilen clamd. UAT bunu şöyle sağlar:

| Parça | Nasıl |
|---|---|
| S3 | `s3` servisi: CI dosya kapısının kaynaktan derlenen MinIO'su (`infra/s3-gate/Dockerfile`, sabit kaynak revizyonu + sha256). İmaj `ghcr.io/kadirvurgun/poseidon-s3:minio-9e49d5e7a648`; UAT iş akışı yoksa bir kez derleyip yükler. Veri `s3-data` biriminde. 384 MB bellek sınırı. |
| TLS | Caddy aynı `UAT_DOMAIN` sertifikasını iç ağda `:9443` portunda sunar ve isteği değiştirmeden `s3:9000`'e iletir. 9443 sunucuda **yayımlanmaz**: yalnız compose ağlarındaki API erişir. API ayarı `SecureFiles:S3:Endpoint = https://UAT_DOMAIN:9443`. |
| Kova | `poseidon-uat-files`, versioning açık. `python3 manage.py storage` (idempotent) oluşturur; deploy her seferinde çalıştırır. Yalnız sunucunun loopback'inde `127.0.0.1:9000` açıktır. |
| Sırlar | `python3 manage.py files-secrets` bir kez üretir, asla döndürmez: `secrets/s3.env` (MinIO kök çifti), `secrets/files.env` (API için aynı çift, `POSEIDON_FILES_S3_ACCESS_KEY/SECRET_KEY`). Yapılandırmaya yalnız referans adları yazılır. UAT basitleştirmesi: API MinIO kök çiftini kullanır (kova düzeyinde ayrı kullanıcı yok). |
| Tarayıcı | `clamav` servisi `clamav/clamav:1.5.4@sha256:bda3…` (CI kapısıyla aynı sabit imaj), `network_mode: service:api`: API `127.0.0.1:3310`'a bağlanır. `infra/uat/clamav/clamd.conf`: `ConcurrentDatabaseReload no` (imza yenilemesinde bellek iki katına çıkmaz; yenileme sırasında onlarca saniye tarama beklenir/başarısız olur), akış sınırı 6 MB. 1792 MB bellek sınırı; ilk açılışta imzaların inmesi ve yüklenmesi birkaç dakika sürer, bu sürede yükleme `scanner_unavailable` benzeri hatayla reddedilir. Yeni bir API konteyneri oluşunca deploy clamav'ı yeniden oluşturur (eski ağ ad alanı ölür). |
| Spool | API'nin özel geçici alanı `/var/lib/poseidon/files` (`file-spool` birimi); kalıcı depo değildir. |
| Sınırlar | En çok 5 MiB; PNG, JPEG, PDF. Saklama referansı `uat-synthetic-v1`. |

Bellek toplamı (sınırlar): api 1536 + postgres 1536 + clamav 1792 + s3 384 + web 256 + mailpit 128 ≈ 5,6 GB (m7i-flex.large: 8 GB). Keycloak'ın 1 GB'ı IDENTITY-LOCAL-01 ile boşaldı. Disk: clamav imajı ~0,4 GB + imzalar ~0,4 GB, MinIO imajı ~0,1 GB, dosyalar en çok 5 MiB/dosya.

Kontrol (sunucuda): `POSEIDON_TAG=$(cat deployed-tag) docker compose -f compose.uat.yaml ps s3 clamav` ve `... logs --tail 50 clamav` (`clamd started` / `Database correctly reloaded`). Kova: `python3 manage.py storage` → `storage ready: bucket poseidon-uat-files, versioning enabled`.

Yedek: `backup.sh` yalnız PostgreSQL'i yedekler; MinIO verisi (`s3-data`) yedeklenmez. UAT'de dosyalar sentetik test kanıtıdır; geri yüklenen bir veritabanı yedeğindeki dosya kayıtları MinIO'da yoksa indirme `file_bytes_unavailable` verir.

Bildirimler: `manage.py render` her sentetik gemi/römorkör için iki KURGUSAL uygulama içi bildirim yolu yazar (`Notifications:Rules`, bakım planı `Due` → Warning, `ReviewRequired` → Info; sürüm `UAT-NOTIFY-v1`). Bu, bildirim ekranındaki "Bildirim politikası kullanılamıyor" durumunu kaldırır; şirket kararı değildir. Ürünün bu motoru yalnız bakım planı durumlarını bildirir; "iade edildi/onaylandı → hazırlayana bildirim" ayrı bir ürün işidir.

### Mürettebat politikaları (KURGUSAL) — UAT4, 07.12.2026

Bu ayarlar olmadan API mürettebat atamasını, vardiya/nöbet seçicilerini ve kişi adlarını kapalı tutar (tasarım gereği "fail closed"). `manage.py render` aşağıdakileri `config/appsettings.Staging.json` içine yazar; hepsi **KURGUSAL UAT operatör ayarıdır**, onaylı bir katalog, hukuki işleme amacı veya anahtar saklama kararı değildir. Her politika sürümü `UAT-FICTIONAL-` ile başlar; kaydedilen her beyan bu sürümü taşır.

| Bölüm | UAT değeri | Kimin kararı (gerçek ortamda) |
|---|---|---|
| `CrewAssignmentPolicy` | `UAT-FICTIONAL-crew-assignment-v1`; saat dilimi `Europe/Istanbul`; etkin durum `Onboard`, planlı durum `Planned`; kaynak türleri `SyntheticUnverified`, `UserDeclaredUnverified`, `ImportedDeclaredUnverified`; `RequireSourceObservation=false`; `SuitabilityGate=Advisory` (RAD-004: onaylı dinlenme saati kuralı henüz yok, REST_HOURS hep UNKNOWN; `Enforced` her gemide bildirimini reddederdi. Advisory'de kayıt engellenmez, sonuç değerlendirilir, `crew_assignment_not_eligible_advisory` ile denetlenir ve panelde uyarı görünür) | Şirket: durum adları, referans saat dilimi, kaynak gözlemi şartı, uygunluk kapısı modu (varsayılan `Enforced`; kurallar yapılandırılınca `Enforced`) |
| `CrewPositionPolicy` | `UAT-FICTIONAL-crew-position-v1`; KURGUSAL seed pozisyonları (`UatMasterDataFixtures` ShipCrew/TugCrew, 4 gemi × 5 + 2 römorkör × 3 = 26 satır), `StartInclusiveEndExclusive` | Şirket: gerçek pozisyon kataloğu (uygulamadaki taslak→inceleme→kabul akışı bu yapılandırmanın önüne geçer) |
| `CrewIdentityPolicy` | `UAT-FICTIONAL-crew-identity-v1`; amaç `UAT-FICTIONAL-crew-identity`; `MutableDeclaration`; yalnız UAT kiracısı | Gizlilik/hukuk: işleme amacı, sicil no doğal anahtar kuralı |
| `CrewProfilePolicy` | `UAT-FICTIONAL-crew-profile-v1`; amaç `UAT-FICTIONAL-crew-profile`; 16 alan (kimlik/iletişim/istihdam/sağlık yetki grupları); KURGUSAL seçenek listeleri (uyruk, dil, gemi tipi deneyimi); anahtar `uat-k1` → `POSEIDON_CREW_PROFILE_KEY_UAT_K1` | Gizlilik/hukuk: amaç, alan listesi, saklama; BT güvenliği: anahtar saklama ve döndürme |

**Anahtar.** `python3 manage.py crew-secrets` (deploy her seferinde çalıştırır) `secrets/crew.env` dosyasını bir kez üretir: 32 rastgele bayt, base64, dosya hakkı 600. Değer ekrana veya deploy günlüğüne yazılmaz; yapılandırmada yalnız değişken adı geçer. Dosya varsa dokunulmaz; bozuksa komut `crew_key_invalid` ile durur ve dosyayı **değiştirmez** (bu anahtarla şifrelenmiş adlar onsuz okunamaz). compose bu dosyayı API'ye `env_file` olarak verir.

**Yedek.** `backup.sh` yalnız PostgreSQL'i yedekler; `secrets/` dizini yedeklenmez. Bir veritabanı yedeği ancak aynı `secrets/crew.env` ile okunabilir: dosyanın bir kopyasını sunucu dışında güvenli bir yerde saklayın. Anahtar kaybolursa şifreli ad/sicil/kişisel alanlar `Unavailable` görünür; veri silinmez.

**Değişiklik.** Bir değeri değiştirmek politika parmak izini değiştirir; aynı sürümle değiştirilirse mevcut atamalar `PolicyStale` olur. Değer değiştirirken sürümü de artırın (`manage.py` içindeki `CREW_*_VERSION`).

### Deploy nasıl çalışır ve başarısız olursa ne olur
İş akışı dosyaları canlı dosyaların üzerine değil, o koşuya ait `incoming-<koşu>-<deneme>/` dizinine yükler. O dizindeki `deploy.sh` önce kilidi alır (`state/lock`; en çok 10 dakika bekler), sonra canlı seti (`compose`, betikler, `capabilities.json`, `clamav/`, üretilmiş yapılandırma, `profiles.json`) `previous/` dizinine kopyalar, sonra yenisini kurar. Herhangi bir adım başarısız olursa eski dosyalar ve önceki imajlar geri gelir, sağlık yeniden denetlenir.

| Çıkış | Son satır | Anlamı |
|---|---|---|
| 0 | `deploy ok` | Yeni sürüm çalışıyor |
| 1 | `ROLLBACK OK` | Deploy başarısız; önceki sürüm çalışıyor ve sağlıklı |
| 2 | `refused` / `incomplete` | Hiçbir şey değişmedi |
| 3 | `ROLLBACK FAILED` / `not possible` / `INCOMPLETE` | Sağlıklı sürüm doğrulanamadı: elle müdahale edin |

Sağlık denetimi: API ve web konteynerleri istenen imajla çalışıyor, `/health/live` yanıt veriyor ve oturumsuz `GET /api/v1/companies` **401** dönüyor. Üründe hazır olma (readiness) ucu yoktur; bu istek önce denetim kaydını veritabanına yazmak zorundadır, yazamazsa 503 döner. Bu istek her seferinde **iki** "oturumsuz" güvenlik olayı bırakır (reddedilen okuma ve reddedilen erişim); denetim tekrarlanırsa sayı artar.

**Kilit:** `deploy.sh`, `restore.sh` ve `manage.py`'nin değiştiren komutları aynı anda çalışmaz. `manage.py` ve `restore.sh` 10 saniye sonra `busy` / `refused` ile vazgeçer ve hiçbir şey değiştirmez. Kilit süreçle birlikte biter; dosyayı silmeyin. Gece yedeği kilit almaz.

**Yarıda kesilen deploy** (sunucu kapandı, süreç öldürüldü): `state/deploying` dosyası kalır. Canlı dosyalar karışık olabilir, `previous/` son çalışan settir ve korunur. Yapılacak: iş akışını yeniden çalıştırmak. Sonraki deploy başarısız olursa yine bu set geri gelir. Dosyayı elle silmeyin, yoksa karışık set "önceki" sayılır. SSH bağlantısının kopması deploy'u veya geri dönüşü durdurmaz; sonuç `deploy-history.log` içindedir.

Veritabanı şeması **geri alınmaz**. Eski sürüm yeni şemayla çalışamıyorsa geri yükleme gerekir.

**İş akışı olmadan elle deploy** (imajlar sunucuda derlendiyse): dosyaları aynı biçimde `incoming/` dizinine (adı `incoming` ile başlamalıdır) kopyalayın ve `SKIP_PULL=1 bash incoming/deploy.sh <tag> <sha>` çalıştırın. Canlı dosyaların üzerine kopyalarsanız eski set geri alınamaz; betik bunu uyarı olarak yazar.

### Geri dönüş
Actions → UAT deploy → Run workflow → `ref` = `main`'deki önceki iyi commit'in **tam SHA**'sı. Otomatik koşu asla geri gitmez: dağıtılmış commit'in atası olan bir commit `older_than_deployed` ile reddedilir (eski bir yeşil koşunun yeniden çalıştırılması). Kilitli kurulumdan önceki commit'ler elle de `predates_staged_upload` ile reddedilir. Daha eskisi gerekirse hatayı düzelten yeni bir commit'i normal yoldan yayınlayın.

### Şifreli ve sunucu dışı yedek (RAD-003, INF-02)
**Güvenlik sertleştirmesi 25.12.2026'dan itibaren düz yedek varsayılan olarak REDDEDİLİR.** `backup-recipients.txt` içinde bir `age1...` açık anahtarı yoksa `backup.sh` hiçbir dosya yazmaz ve `backup_encryption_required` ile çıkar (çıkış 2). Yalnız bilerek düz yedek isteyen bir geliştirme sunucusu `backup.env` içine `POSEIDON_BACKUP_ALLOW_UNENCRYPTED=1` yazar; `POSEIDON_BACKUP_REQUIRE_ENCRYPTION=1` bunu da reddeder. Deploy, dosyalara dokunmadan önce `backup.sh --check` ile bunu sınar ve ayar yoksa `deploy REFUSED: backups are not configured` ile durur (çıkış 2, hiçbir şey değişmez). Betikler yalnız sahte `docker`/`age`/`rclone` ile test edildi.

- **Data Protection anahtarları:** her yedekle birlikte API'nin anahtar halkası (`dataprotection-keys` birimi) `poseidon-<zaman>-<etiket>.dpkeys.tar[.age]` (+ `.sha256`) olarak yazılır; şifreli kurulumda aynı `age` alıcısıyla. Bu anahtarlar olmadan geri yüklenen veritabanındaki korunmuş değerler (MFA/TOTP sırları, dış sağlayıcı sırları, bekleyen girişler, kuyruktaki bildirim içerikleri) okunamaz. Anahtar halkası okunamazsa yedeğin tamamı başarısız sayılır. Sunucu dışı kopya bu dosyayı da taşır.
- **Saklama:** yerel `POSEIDON_BACKUP_RETENTION_DAYS` (varsayılan 14), sunucu dışı `POSEIDON_BACKUP_OFFSITE_RETENTION_DAYS` (varsayılan 90).

- **Anahtar çifti (sunucu DIŞINDA, operatör bilgisayarında):** `age-keygen -o poseidon-uat-backup.key` → çıktıdaki `Public key: age1...` satırı açık anahtardır. `.key` dosyası özel anahtardır: sunucuya **konmaz**, parola yöneticisi/kasa + çevrimdışı ikinci kopya ile saklanır. Kaybolursa şifreli yedekler açılamaz.
- **Açık anahtarı sunucuya koyun:** `/opt/poseidon-uat/backup-recipients.txt` (her satırda bir `age1...`; `#` yorum). İkinci bir kurtarma anahtarı için ikinci satır ekleyin. Dosyada `age1...` dışında bir satır varsa (ör. yanlışlıkla yapıştırılmış özel anahtar) yedek `backup_recipients_invalid` ile reddedilir. `age` paketi `bootstrap-vps.sh` ile kurulur; eski sunucuda bir kez `sudo apt-get install age`.
- Sonra yedek `poseidon-<zaman>-<etiket>.dump.age` + `.sha256` olur; sunucu kendi yedeğini **okuyamaz**, bu yüzden içindekiler listesi (TOC) yedek anında kontrol edilmez — yalnız `age` başlığı ve boyut. İçeriği geri yükleme provası kanıtlar.
- Ayarlar `/opt/poseidon-uat/backup.env` dosyasındadır (gece cron'u ve deploy da okur; yalnız `POSEIDON_BACKUP_*=değer` satırları, kabuk olarak çalıştırılmaz).
- Şifrelemeyi zorunlu kılmak (önerilen, anahtar konduktan sonra): `backup.env` içine `POSEIDON_BACKUP_REQUIRE_ENCRYPTION=1`; alıcı dosyası yoksa yedek `backup_encryption_required` ile hata verir (çıkış 2).
- **Sunucu dışı kopya (izolasyon):** `backup.env` içinde `POSEIDON_BACKUP_OFFSITE=rclone:<uzak>:<yol>` veya `rsync:<kullanıcı@sunucu>:<yol>`. Yalnız şifreli dosya kopyalanır; düz yedek `offsite_refused_plaintext` ile reddedilir. Kimlik bilgileri yalnız operatörün `rclone config`/SSH yapılandırmasındadır, betikte veya logda yoktur; araç çıktısı `logs/backup-offsite-<zaman>.log` (600). Kopya başarısızsa çıkış 4 ve yerel yedek durur; deploy bunu yalnız uyarı olarak yazar. Ayrı saklama: rclone'da `POSEIDON_BACKUP_OFFSITE_RETENTION_DAYS` (varsayılan 90); rsync hedefinde saklama hedef sunucuda bir görevle yapılır. Hedefte sürümleme/silme koruması (ör. nesne kilidi) önerilir.
- **Geri yükleme:** özel anahtarı yalnız işlem süresince sunucuya getirin (`umask 077`), sonra silin:
  ```bash
  bash restore.sh poseidon backups/poseidon-<zaman>-<etiket>.dump.age --identity ~/poseidon-uat-backup.key [--swap]
  shred -u ~/poseidon-uat-backup.key
  ```
  Önce `.sha256` kontrol edilir; dosya geçici 700 dizine açılır ve her durumda silinir. Yanlış anahtar veya bozuk dosyada canlıya dokunulmaz.
- **Üç ayda bir geri yükleme provası (operatör görevi — henüz YAPILMADI):** sunucu dışı kopyadan bir `.dump.age` (ve yanındaki `.dpkeys.tar.age`) alın ve `bash restore.sh poseidon <dosya>.dump.age --identity <anahtar> --verify` çalıştırın. Komut yeni bir kopyaya yükler, tablo ve EF migration geçmişini, anahtar halkası arşivinin açılıp en az bir `key-*.xml` anahtar dosyası içerdiğini kontrol eder (arşiv yoksa, boşsa veya okunamazsa prova BAŞARISIZ, çıkış 1) ve kopyayı **siler**; canlı veritabanına ve canlı anahtar halkasına dokunmaz. `restore VERIFIED` görülmezse yedek güvenilir değildir. Tarih, dosya, süre ve sonucu `deploy-history.log`'a ve faz raporuna yazın.

### Geri yükleme
**Bu işlem gerçek bir sunucuda henüz prova edilmedi.** Yalnız sahte `docker` ile test edildi. İhtiyaç doğmadan önce 1. adımı deneyin; canlı veritabanına dokunmaz (risk: yalnız disk alanı ve süre).

1. Yeni, boş bir veritabanına yükleyin (`--exit-on-error`; ilk hatada durur ve yarım kopyayı siler):
   ```bash
   bash restore.sh poseidon backups/poseidon-<zaman>-<etiket>.dump
   ```
2. Sonuç iyiyse değiştirin. Komut dosyayı yeniden yükler, web+API'yi durdurur ve iki adı tek işlemde değiştirir. Risk: UAT kapanır; yedekten sonra girilen her şey yeni canlı veritabanında yoktur (eskisinde kalır):
   ```bash
   bash restore.sh poseidon backups/poseidon-<zaman>-<etiket>.dump --swap
   ```
3. Uygulama **kapalı** kalır. Şema çalışan sürüme uyuyorsa betiğin yazdığı `up -d` komutunu çalıştırın; daha eski bir şemaysa "Geri dönüş" ile uygun sürümü yayınlayın.
4. Geri almak: eski veritabanı `poseidon_before_<zaman>` adıyla durur. `web api` durdurulup `psql -U poseidon -d postgres` içinde `ALTER DATABASE poseidon RENAME TO poseidon_rejected; ALTER DATABASE poseidon_before_<zaman> RENAME TO poseidon;` çalıştırılır. Fazla kopyaları ancak doğruladıktan sonra `dropdb` ile silin.

Hesaplar, parola özetleri ve MFA kayıtları `poseidon` veritabanındadır; ayrı bir kimlik veritabanı yoktur. `backup.sh` yalnız `poseidon`'u yedekler; `restore.sh` yalnız `poseidon` kabul eder. IDENTITY-LOCAL-01 öncesi yedek setlerindeki `keycloak-*.dump` dosyaları yok sayılır (`restore.sh keycloak ...` reddedilir). Risk: yedekten sonra açılan hesaplar ve değişen parolalar kaybolur; `state/users.json`'da olup veritabanında parolası olmayan hesap için `python3 manage.py reset-password <kullanici>`. `POSEIDON_BACKUP_OFFSITE` ayarlanana kadar yedekler aynı sunucudadır; sunucunun kaybına karşı koruma değildir.

## 4. Yetki profilleri

`state/profiles.json` kaynak koddaki kapalı yetki listesinden üretilir ve **her deploy'da yeni sürümün yetkileriyle tamamlanır**. Dosyayı elle düzenlemek serbesttir: `render` eklediğiniz ve çıkardığınız yetkileri aynı dosyadaki `_overrides` bölümünde fark olarak saklar ve her yeni sürümde yeniden uygular.

Eski biçimdeki dosya ilk render'da dönüştürülür; aslı `state/profiles.json.before-overrides` olarak kalır. Eski dosya hangi sürümde üretildiğini söylemez. Bu yüzden bir yetki, dosyanın herhangi bir profilinde veya `excludedAuthorityPermissions` listesinde adı geçiyorsa "operatör çıkardı", hiç geçmiyorsa "yeni sürümde geldi" sayılır. Yalnız bir profilden çıkarılan yetki çıkarılmış kalır. **Sınırlar:** elle *onay profilleri dahil bütün* profillerden çıkarılmış sıradan bir yetki yeni sanılır ve geri gelir; profilleri farklı sürümlerde üretilmiş bir dosyada yeni bir yetki yanlışlıkla "çıkarılmış" sayılabilir. Render eklenen, çıkan ve çıkarılmış kalan her yetkiyi adıyla yazar (`profile admin: + ...`, `- ...`, `stays removed ...`); ilk deploy'un çıktısını okuyun.

- `admin`: kullanıcı yönetimi dahil sıradan yetkiler (`membership.manage`).
- `po`: admin'den kullanıcı/kayıt saklama yönetimi çıkarılmış hâli; kiracı genelinde okuma/yazma. Gemi/römorkör, şirket ve personel tanımlar; Limanlar, Tedarikçiler, İş izni iş türleri ve Zorunlu sertifikalar listelerinin taslağını hazırlar (`config.draft`, SET-01 12.12.2026). Listeyi onaylamak (`config.approve`) ikinci, adıyla atanmış `onay`/`admin-onay` hesabındadır.
- `viewer`: yalnız okuma.
- `proje` (PO-UAT U-22, 05.12.2026): Rol UAT kayıtları, pilot kapısı/programı/genel görünümü ve ölçülen değer (`uat.*`, `pilot.*`, `value.*` okuma/kayıt yetkileri) yalnız bu profildedir; `admin`, `po`, `viewer`, `admin-onay`, `onay` bu proje ekranlarını görmez. Mevcut kurulumda `python3 manage.py render` ile yeniden üretilir; proje ekibi hesabı `--profile proje` ile eklenir.
- `excludedAuthorityPermissions`: verify/approve/decide/sign/attest/close/release/owner/override vb. `admin`, `po` ve `viewer` profillerine **varsayılan olarak verilmez** ve bu profiller için atama (`*Authorities`) üretilmez. `admin-onay` ve `onay` için bkz. "Onay testi". Bir akışın uçtan uca denenmesi için birine eklemek, bu SENTETİK ortam için bilinçli bir operatör kararıdır; gerçek bir imza/onay değildir. Düzenleme sonrası `python3 manage.py render` ve API'nin yeniden oluşturulması gerekir (`... compose.uat.yaml up -d --force-recreate --no-deps api`).

## 5. Açık güvenlik maddeleri

Bunlar bilinen ve **kapatılmamış** maddelerdir. Ortamın yalnız sentetik veri taşıması riski azaltır, ortadan kaldırmaz.

| Madde | Durum ve risk | Yol |
|---|---|---|
| Migrator süper kullanıcıyla bağlanır | INF-01 ile API artık `poseidon_app` rolüyle bağlanır (aşağıda). Migrator, `backup.sh` ve `restore.sh` hâlâ önyükleme süper kullanıcısı `poseidon`'u kullanır; nesnelerin sahibi odur. | Ayrı, süper kullanıcı olmayan bir sahip rolü ve `REASSIGN OWNED` (bakım penceresi, ayrı iş) |
| Deploy anahtarı root'a eşittir | `deploy` kullanıcısı `docker` grubundadır; `UAT_SSH_KEY`'i ele geçiren sunucunun tamamını ele geçirir. SSH bütün internete açıktır. | Anahtarı `authorized_keys` içinde sabit komuta bağlamak (`restrict,command=...`) ve dosya yüklemeyi o komuttan geçirmek; root'suz Docker; IP kısıtı |
| CSP yok | Caddy `Content-Security-Policy` göndermez; bir XSS açığını tarayıcı sınırlamaz. | `Content-Security-Policy-Report-Only` ile başlayıp SPA ve `/mail/` için ayrı politika |
| Sunucu ayrıntıları herkese açıktır | Alan adı ve sunucu türü önceki commit'lerde yazılıdır. Güncel belgelerden çıkarıldı, Git geçmişinde kalır; TLS sertifika kayıtları da alan adını yayınlar. | Adresi gizli saymamak; gerekirse yeni adres |
| Sabitlenmemiş imajlar | `dotnet/sdk:10.0.403`, `dotnet/aspnet:10.0`, `dotnet/runtime:10.0`, `node:26.13.0-bookworm-slim` ve `caddy:2.10.2-alpine` özetle (digest) sabit değildir; aynı commit farklı taban ile derlenebilir. GitHub Actions da etiketle çağrılır. | Digest sabitleme ([bağımlılık politikası](../dependency-policy.md)) |
| Kullanıcılar için ikinci faktör | Yerleşik kimlik MFA'yı destekler (IDENTITY-LOCAL-01); UAT'de zorunlu kılınıp kılınmadığı ürün ayarına bağlıdır, sunucuda doğrulanmadı. | Zorunlu MFA politikası |
| Posta kutusu herkese açık adreste | `/mail/` internetten erişilebilir; yalnız Mailpit'in temel kimlik doğrulaması korur. İçinde sentetik hesapların doğrulama/sıfırlama bağlantıları vardır. | Parolayı yalnız test ekibine vermek; gerekirse `mail-secrets --rotate` |
| Yedekler | Şifre anahtarı konana kadar deploy reddedilir (INF-02). Sunucu dışı hedef ve geri yükleme provası operatör işidir; prova edilmedi. | `POSEIDON_BACKUP_OFFSITE` ve `restore.sh --verify` |

### API veritabanı rolü (INF-01, 25.12.2026 — deploy ile otomatik)
API artık önyükleme süper kullanıcısıyla değil, en az yetkili `poseidon_app` giriş rolüyle bağlanır. Yeni kurulumda da mevcut UAT veritabanında da deploy bunu kendisi yapar; elle adım yoktur:

1. `manage.py app-db-secrets` (compose'dan önce, bir kez): `secrets/app-db.env` (600) içinde `poseidon_app` bağlantı dizesi ve rastgele parola. Hiç yazdırılmaz, döndürülmez.
2. Migration ve sentetik seed'den sonra, API başlamadan önce `manage.py db-roles`: `infra/uat/app-role.sql` postgres konteynerinde `poseidon` olarak tek işlemde çalışır. Parola sunucuya hiç gitmez; yerine SCRAM-SHA-256 doğrulayıcısı gönderilir (sunucu logu ve `pg_stat_activity` parolayı göremez). Betik her deploy'da yeniden uygulanır (idempotent), böylece yeni migration'ların tabloları da hak alır.
3. Haklar: `LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS`, hiçbir role üyelik yok (`COPY ... PROGRAM`, dosya okuma yok). Yalnız `poseidon` veritabanına `CONNECT`; diğer veritabanlarında (`postgres`, eski `keycloak`) PUBLIC'in `CONNECT` hakkı kaldırılır (`keycloak` kendi rolünün sahipliğinde olduğundan onun için çalışmaya devam eder). Şemalarda yalnız `USAGE` (`CREATE` yok: DDL yok). Tablolarda `SELECT, INSERT, UPDATE, DELETE`; `TRUNCATE/REFERENCES/TRIGGER` hiçbir yerde yok. `audit` şemasında (AuditEvents, SecurityEvents) yalnız `SELECT, INSERT`; `__EFMigrationsHistory` yalnız `SELECT`. Rol tablo sahibi olmadığı için tetikleyicileri kapatamaz.
4. **Varsayılan hak (DEFAULT PRIVILEGES) bilerek yoktur:** migrator elle çalıştırılırsa yeni tablolar API'ye kapalı kalır (güvenli taraf). Elle migration'dan sonra: `python3 manage.py db-roles`.
5. `compose.uat.yaml`: API yalnız `secrets/app-db.env` okur; `secrets/db.env` (süper kullanıcı) yalnız migrator'dadır. Geri dönüş: eski sürüme dönüş eski compose dosyasıyla eski `db.env`'i kullanır; rol durur, zarar vermez.
6. Geri yükleme: döküm `poseidon_app` haklarını içerir. `restore.sh` rol yoksa (yeni sunucu) önce onu `NOLOGIN` olarak oluşturur; `--swap` sonrası `python3 manage.py db-roles` çalıştırın.
7. CI kanıtı: `tests/Poseidon.Persistence.Tests/AppRolePostgresTests.cs` aynı betiği gerçek PostgreSQL 18'de uygular ve denetimli yazma yolunun bu rolle çalıştığını, DDL/TRUNCATE/denetim güncelleme/tetikleyici kapatma/`COPY PROGRAM`/başka veritabanının reddedildiğini sınar.

## 6. Bu sürüme geçişte elle yapılacaklar

Hiçbiri otomatik uygulanmaz.

| Adım | Nerede | Risk |
|---|---|---|
| `uat` ortamında yalnız `main` dalına izin verin (§1.5) | GitHub | Yok. Dallardan elle deploy artık çalışmaz (istenen budur). |
| **INF-02 (25.12.2026), bir sonraki deploy'dan ÖNCE zorunlu:** `backup-recipients.txt`'ye operatörün `age1...` açık anahtarını koyun (§3 "Şifreli ve sunucu dışı yedek"). Konmazsa deploy `deploy REFUSED: backups are not configured: backup_encryption_required` ile hiçbir şeyi değiştirmeden durur. Yalnız geliştirme sunucusunda bilinçli olarak `backup.env` → `POSEIDON_BACKUP_ALLOW_UNENCRYPTED=1` | Operatör bilgisayarı + sunucu | Özel anahtar kaybolursa şifreli yedekler açılamaz |
| INF-01 (25.12.2026): API veritabanı rolü deploy ile otomatik kurulur (§5 "API veritabanı rolü"). Deploy'dan sonra: `POSEIDON_TAG=$(cat deployed-tag) docker compose -f compose.uat.yaml exec -T postgres psql -U poseidon -d poseidon -c '\du poseidon_app'` ile rolün süper kullanıcı olmadığını görün | Sunucu | Yalnız okur |
| Kapsayıcı sertleştirmesi (25.12.2026): bütün servisler `no-new-privileges`, `cap_drop: [ALL]` (Caddy yalnız `NET_BIND_SERVICE`; postgres/clamav sahiplik ve kullanıcı değiştirme yetkileri), API/migrator/Caddy/Mailpit salt okunur kök dosya sistemiyle çalışır. İlk deploy'dan sonra `docker compose ps` ile her servisin `healthy`/`running` olduğunu kontrol edin | Sunucu | Bir servis açılmazsa deploy otomatik geri döner; günlük `logs/deploy-*.log` |
| İlk deploy'dan önce `cp -p state/profiles.json ~/profiles.json.yedek` | Sunucu | Yok |
| İlk deploy'dan sonra `python3 manage.py list-users` ile her hesabın profilini, sonra `state/profiles.json` → `_overrides` bölümünü gözden geçirin | Sunucu | Yeni sürümlerin yetkileri ilk kez görünür; beklenmeyen bir yetkiyi dosyadan silip `render` çalıştırın. `admin` hesapları sözleşme/bağlantı yürürlüğe alma ve güvenlik askıya alma yetkisini kaybeder (bkz. "Onay testi") |
| İçe aktarılmış üyelerin kayıtlı rol bağlamı (aşağıdaki sorgu) | Sunucu | Yalnız okur |
| Geri yükleme provası (§3 "Geri yükleme", 1. adım) | Sunucu | Yalnız disk alanı; canlı veritabanına dokunmaz |
| RAD-003: `sudo apt-get install age`; anahtar çiftini sunucu dışında üretip açık anahtarı `backup-recipients.txt`'ye koyun; `bash backup.sh manual` ile `.dump.age` oluştuğunu görün; sonra `backup.env` içine `POSEIDON_BACKUP_REQUIRE_ENCRYPTION=1` (§3 "Şifreli ve sunucu dışı yedek") | Operatör bilgisayarı + sunucu | Özel anahtar kaybolursa şifreli yedekler açılamaz; iki kopya saklayın |
| RAD-003: sunucu dışı hedef (rclone uzak veya rsync) ve `POSEIDON_BACKUP_OFFSITE`; üç ayda bir geri yükleme provası | Operatör | Hedef kimlik bilgisi yalnız operatör yapılandırmasında |
| Eski yarım yedekler: 0 baytlık `backups/*.dump` dosyalarını silin (`find backups -size 0`) | Sunucu | Eski betik hata anında yarım dosya bırakabiliyordu; sonucu silmeden önce listeyi okuyun |
| PO-UAT2: ilk deploy sonrası `python3 manage.py storage` çıktısını ve `clamav` günlüğünü kontrol edin; seed seti `fleet-v2` bir kez çalışır (DEMO-OP Etkin, KURGUSAL ana veri) | Sunucu | Yok; her adım idempotent |
| **IDENTITY-LOCAL-01 deploy'undan hemen sonra, bir kez:** `python3 manage.py migrate-local` | Sunucu | Keycloak kalktığı için eski hesapların POSEIDON'da parolası yoktur. Komut `state/users.json`'daki her hesaba (`subject` artık `actorId`, `identity: local`) yerel hesap ve ilk girişte değiştirilecek geçici parola verir; her parolayı **bir kez** yazar. Ardından `adopt-users` çalışır (1.6b): kullanıcılar veritabanına devredilir ve ekrandan yönetilir. Tekrar çalıştırmak parola almış ve devredilmiş hesaplara dokunmaz. Parolaları güvenli kanaldan iletin. Bu yapılana kadar eski kullanıcılar giremez. |
| IDENTITY-LOCAL-01: posta kutusu parolasını `secrets/mail.env` içinden okuyun (deploy günlüğüne yazılmaz) veya `python3 manage.py mail-secrets --rotate` ile yenisini alın | Sunucu | Yok |
| IDENTITY-LOCAL-01: eski Keycloak artıkları | Sunucu | Deploy `--remove-orphans` ile Keycloak konteynerini kaldırır; **veritabanını silmez**. `keycloak/`, `postgres-init/`, `secrets/keycloak.env`, `secrets/keycloak-db-password` ve `api.env` içindeki `POSEIDON_OIDC_CLIENT_SECRET` satırı yerinde kalır; IDENTITY-LOCAL-01 öncesi bir sürüme geri dönüş Keycloak'ı bunlarla yeniden başlatır. Böyle bir geri dönüşe gerek kalmadığına karar verince, isteğe bağlı: `bash backup.sh pre-keycloak-drop` (artık yalnız `poseidon`'u yedekler; eski `keycloak-*.dump` yedekleri 14 gün durur), sonra `POSEIDON_TAG=$(cat deployed-tag) docker compose -f compose.uat.yaml exec -T postgres psql -U poseidon -d postgres -c 'DROP DATABASE keycloak;'` ve `-c 'DROP ROLE keycloak;'`; ardından yukarıdaki dosya ve dizinler silinebilir. Geri alınamaz. |
| **UXF-01 (23.12.2026) Copilot varsayılan modeli değişti:** sunucu varsayılanı `claude-opus-5-5` → `claude-sonnet-5-6`. `secrets/copilot.env` (veya `api.env`) içinde `Copilot__Models` tanımlı olup `Copilot__Model` verilmemişse ve liste `claude-sonnet-5-6`'yı içermiyorsa API açılışta `Invalid Copilot configuration.` ile durur. Deploy'dan önce `Copilot__Model`'i açıkça verin (listede olan bir model, ör. `python3 manage.py copilot-model claude-opus-5-5`) veya listeye `claude-sonnet-5-6` ekleyin | Sunucu | Yapılmazsa API konteyneri başlamaz (sağlık kontrolü kırmızı); `Copilot__Models` tanımsız kurulumlar etkilenmez |
| Caddy önüne bir yük dengeleyici/CDN koyarsanız `trusted_proxies`'i yalnız onun adresleriyle geri ekleyin | Kod | Eklenmezse hız sınırı bütün kullanıcıları tek adres görür; geniş eklenirse istemci adresi sahtelenebilir |

**Kayıtlı rol bağlamı denetimi.** Ürün, yapılandırmadan içe aktarılan üyeliğin rol bağlamını o günkü değeriyle saklar. Menü rolleri sonradan tek role indirildiği için (`UAT-NAVIGATION-v2`) daha önce içe aktarılmış bir üyede eski değer kalmış olabilir. O kişi girer ve okur, fakat **bütün yazma işlemleri reddedilir** ve yönetici sayılmaz. Salt okunur sorgu:

```bash
POSEIDON_TAG=$(cat deployed-tag) docker compose -f compose.uat.yaml exec -T \
  -e PGOPTIONS='-c default_transaction_read_only=on' postgres psql -U poseidon -d poseidon -c "
SELECT m.\"AccountId\", m.\"Status\", m.\"RoleContext\"
FROM identity.\"Memberships\" m
WHERE m.\"Source\" = 'ConfigurationImport'
  AND m.\"RoleContext\" IS DISTINCT FROM '6ed15a9f-76ee-55ee-859f-625e1909e1d3'
ORDER BY m.\"AccountId\";"
```
Sıfır satır: sorun yok (üye hiç içe aktarılmamış da olabilir; o zaman yapılandırma geçerlidir). Satır çıkarsa: `AccountId` değerini `state/users.json` içindeki `actorId` ile eşleyin ve bildirin. Tabloyu elle güncellemeyin: denetim kaydı atlanır. Üründe bu değeri yenileyen bir işlem bulunmadı; düzeltme ayrı bir ürün işidir.

## 7. CI dakikaları ve gizli repo

Ücretsiz planda gizli repolar ayda 2.000 Actions dakikası alır (Windows ×2).

**UAT sunucusuna self-hosted runner kurulmaz (INF-05, güvenlik sertleştirmesi 25.12.2026).** `backend-foundation.yml` her push/PR'da çalışır ve işleri Docker ister; Docker erişimi olan bir runner kullanıcısı sunucuda root'a eşittir. Herhangi bir dalın test kodu veya ele geçirilmiş bir npm/NuGet bağımlılığı (`npm ci` yaşam döngüsü betikleri) `/opt/poseidon-uat/secrets/*`, veritabanı birimi ve Data Protection anahtarlarını okuyabilir, çalışan UAT imajlarını değiştirebilir; build işi `packages: write` taşıdığından GHCR imajlarını da zehirleyebilir.

Dakika gerekiyorsa:
1. Runner'ı UAT'den **ayrı**, geçici (ephemeral) bir VM veya kapsayıcıda çalıştırın (her işten sonra yeniden kurulan; `--ephemeral`), UAT sırlarına ve SSH anahtarına erişimi olmadan. Mümkünse root'suz Docker.
2. Runner grubunu yalnız bu repoya ve gerekli iş akışlarına sınırlayın; fork PR'larından gelen işleri çalıştırmayın.
3. `UAT_BUILD_RUNNER` yalnız böyle ayrı bir runner'ın etiketini gösterebilir; boşsa GitHub barındırmalı runner kullanılır.
4. Windows işlerinin süresini ölçüp kotaya sığıp sığmadığına karar verin.

**GitHub Actions sabitleme:** iş akışlarındaki eylemler sürüm etiketiyle çağrılır. `renovate.json` `helpers:pinGitHubActionDigests` ile her eylemi tam commit SHA'sına ve sürüm yorumuna sabitleyen PR açar; bu PR'lar gözden geçirilip birleştirilmelidir (SHA'lar elle uydurulmaz). Yapı çıktıları (`api-development-build`, `frontend-development-build`) 3 gün, kanıt dosyaları en çok 30 gün saklanır.
