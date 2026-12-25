# SEC-HARDENING-20261225 — Güvenlik incelemesi ve sertleştirme (25.12.2026)

Dal: `security/hardening-20261225` (taban `origin/main@67e2fb16`, UAT'de çalışan kod). Durum: AUTHORED_LOCALLY_VERIFIED_CI_PENDING_NOT_ACCEPTED.

## Kapsam ve yöntem
Kullanıcı talebi (25.12.2026): repo private yapıldıktan sonra tüm kodun detaylı güvenlik incelemesi ve bulguların tek PR'da düzeltilmesi.
Statik kod incelemesi (OWASP Top 10 2025 / API Top 10 / CWE kontrol listeleri; Hadrian OpenHack uzman yönergeleri kontrol listesi olarak), bağımlılık taraması (`dotnet list package --vulnerable`, `npm audit`), git geçmişi sır taraması. Canlı UAT sunucusuna karşı dinamik test YAPILMADI.

Sonuç: SQL injection, XSS, SSRF (bir istisna, aşağıda), path traversal, kimlik doğrulama atlatma veya tenant'lar arası veri sızıntısı bulunmadı. Git geçmişinde gerçek sır bulunmadı. npm audit temiz.

## Düzeltilenler (özet)
**Kimlik/oturum:** anonim 401/403 denetim kaydı taşkını sınırlandı (ağ başına 30/dk, toplam 600/dk; `SecurityAudit:Anonymous`); davetiye yeniden gönderme ve delegasyon onayı veren yöneticinin yetkisini aşamaz (`exceeds_grantor_authority`); OIDC/LDAP sağlayıcı adresi değişince saklı sır yeniden girilmeli; askıdaki üst yetkili hesaplarda yönetici işlemleri yeniden etkinleştirme yetkisine göre denetlenir; harici sağlayıcıyla bağlı hesaba yönetici yerel kimlik oluşturamaz; e-posta kodunu kapatmak mevcut parola ister; API'de CSP/COOP/CORP/Permissions-Policy/X-Frame-Options; OIDC çıkışında id_token_hint ile IdP oturumu kapatılır.
**SSRF:** harici kimlik sağlayıcı arka kanalı (OIDC discovery/JWKS/token, LDAP) loopback/özel/metadata adreslerine bağlanamaz, DNS çözümü sonrası denetim, proxy/redirect yok (`Identity:External:AllowPrivateAddresses` ile özel ağ isteğe bağlı açılır; loopback/metadata asla).
**Dosyalar:** yerel spool reddedilen/S3'e işlenen dosyalardan temizlenir; `FileReconciliationWorker` 24 saatten eski bekleyen yüklemeleri terk eder; kullanıcı başına 20 açık yükleme; yükleme/indirme/içe aktarma/çıkarma hız sınırları; aktif içerikli PDF reddi; JPEG piksel sınırı ve tek çerçeve; mürettebat fotoğrafında GPS reddi, avatar meta verisi temizliği; zip-bomb denetimi gerçek açılan bayt sayar; indirmelerde `CSP: default-src 'none'; sandbox`.
**İş kuralları / görevler ayrılığı:** risk onayı gemi düzenleme yetkisi, kabul insan üyelik ister; drydock doğrulama, industry assurance yazmaları, emniyet olayı triage/soruşturma/kapanış, MoC/PTW/SIMOPS kararları düzenleme yetkisi ister; arıza doğrulayan kapatamaz; atama öneren GO kararı veremez; brifing yazarı yayımlayamaz; bakım erteleme onayı plana bağlı onaylı risk değerlendirmesi ister; görünmeyen römorkör için offline günlük tekrar 404; satın alma, İK sözleşmesi, kişi belgesi, eğitim/yeterlilik, rotasyon planı ve çalışma/dinlenme saatlerinde kişi bazlı (ikinci hesap dahil) kendi kaydını onaylama engeli; kaydedilmiş rapor çalıştırması kaynak raporu okuma yetkisi kalkınca satır göstermez; workflow simülasyonu döngüde durur; ekipman durum komutu commit öncesi yetkiyi yeniden denetler.
**AI:** Copilot sohbeti yalnız kiracı açık onayıyla çalışır (ayarlanmamış = kapalı), çünkü okunabilir kayıt metni dış modele gider.
**UAT kurgusal atamalar:** Staging tek başına yetmez; `Uat__FictionalAppointments=synthetic-only` açık onayı gerekir.
**Frontend/edge:** Caddy'de katı CSP (SPA), COOP/CORP, HSTS includeSubDomains, Permissions-Policy; industry assurance offline kuyruğu tenant+kullanıcı+gemi anahtarlı, çıkışta silinir; kanıt dosyası bağlantısı ve `navigateTo` şema/biçim denetimi; `/agents` UAT'de servis edilmez; üretim source map kapalı.
**Altyapı/CI:** API PostgreSQL'e en az yetkili `poseidon_app` rolüyle bağlanır (DDL yok, audit tablolarında yalnız okuma+ekleme; `infra/uat/app-role.sql`, her deploy'da yeniden uygulanır); yedekler age ile şifreli, Data Protection anahtarları dahil, saklama süresi ve `restore.sh --verify`; şifresiz yedek açık geçersiz kılma ister; pilot-hardening girdileri env üzerinden ve doğrulanır; Actions commit SHA'ya sabitlendi (+ Renovate digest preset); checkout token saklamaz, artifact saklama süreleri; container'larda no-new-privileges, cap_drop, salt okunur kök FS; GHCR girişi geçici Docker config'te; seed Development ortamı yerine Staging + açık anahtar; runbook: UAT sunucusunda CI runner çalıştırılmaz.

## Açık kalanlar (ürün kararı / düşük)
Çeviri (AI translation) varsayılan açık (yalnız yazılan metin gider); HumanReview kararı VERIFIED olmayan doğrulamada (mevcut testler bilinçli kullanıyor); kıyı gözden geçirenlerin muster/tatbikat/kalkış onayı ve SMS DPA adımları gemi düzenleme yetkisi istemiyor; fatura ödeme kaydında görevler ayrılığı yok; belge türü yayınında kişi bazlı dört göz; MFA çerez tekrar sayacı; parola sıfırlama zaman farkı; LDAP kütüphanesi ikinci DNS çözümü; usage-health ve kimlik geçmişi sınırsız okuma; doküman karşılaştırmada PDF inline gösterim (sandbox + yükleme denetimi ile azaltıldı). Ayrıntı ajan raporlarında.

## Operatör eylemi (birleştirmeden sonraki ilk UAT deploy'dan ÖNCE)
1. `/opt/poseidon-uat/backup-recipients.txt` içine age açık anahtarı koyun; yoksa deploy hiçbir şeyi değiştirmeden durur (exit 2).
2. GitHub `uat` environment'ını `main` ile sınırlayın.
3. İlk deploy API'yi `poseidon_app` rolüne geçirir; sağlık denetimi başarısızsa otomatik geri alınır.
4. Copilot UAT'de kullanılacaksa yönetici ayarlardan sohbeti açmalı.

## Doğrulama
- Backend derleme: PASS (0 uyarı/0 hata, warnings-as-errors).
- Domain: PASS 3500/3500. Persistence birim: PASS 409/409 (düzeltme sonrası hedefli 20/20). API birim (yeni sınıflar): PASS 67/67.
- Frontend: tsc PASS, eslint (tümü) PASS, hedefli vitest PASS 43/43 (bir zaman aşımı testine 20 sn süre verildi), OpenAPI üretilen tipler güncel.
- Python UAT betik testleri: 119/122 geçti; 3 deploy testi Windows Git Bash'te 120 sn zaman aşımına düştü (yük altında; ajan tek tek çalıştırınca geçti).
- PostgreSQL integration testleri (yeni: SafetyAuthzHardeningApiTests, AppRolePostgresTests, Purchasing/HR/Crew own-person, SecureFiles, EquipmentLifecycle vb.): DEFERRED_TO_CI (yerel Docker başka oturumda kullanımda).
- Bağımsız QA: PENDING.
