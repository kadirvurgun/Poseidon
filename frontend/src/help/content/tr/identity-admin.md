---
key: identity-admin
title: Kimlik yönetimi
roles: [Tenant Admin]
permissions: [identity.account.read, identity.account.manage, identity.group.manage, identity.title.manage, identity.policy.manage, identity.policy.approve, identity.provider.manage]
related: [user-admin, permission-matrix, platform-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Kimlik yönetimi, POSEIDON'un kendi kimlik sistemini yönetir: kullanıcı girişleri, kullanıcı grupları, ünvanlar, kimlik politikası (şifre gücü, kilitleme, iki adımlı doğrulama, oturum süresi, başka kullanıcı olarak görüntüleme) ve Google, Microsoft, OIDC veya LDAP giriş sağlayıcıları.

## Kim kullanır
- **Kiracı yöneticisi:** girişleri, grupları ve sağlayıcıları yönetir.
- **Politika onaylayıcısı:** başka bir yöneticinin hazırladığı politika taslağını onaylar veya reddeder.
- **Sistem yöneticisi:** politikada **Sistem yöneticisinin yapılandırma değişiklikleri onaya gitmesin** açıksa kendi rol, kimlik politikası, şirket kuralı ve tanım taslaklarını kendisi onaylayabilir.

## Başlamadan önce
- Her sekme kendi yetkisini ister; yetkiniz olmayan sekme "yetkiniz yok" gösterir.
- Kullanıcıların üyelik ve rol yetkileri **Kullanıcılar ve yetkiler** sayfasında, rol tanımları **Yetki matrisi** sayfasında yönetilir.

## Adım adım
1. **Kullanıcılar** sekmesinden **Kullanıcılar ve yetkiler** sayfasını açın; bir üyeyi açtığınızda giriş durumu, oturumlar, profil, erişim kaynakları ve bağlı hesaplar görünür.
2. **Gruplar** sekmesinde grup oluşturun, üye, rol ve yetki ekleyin. Yetki seçici arama yapar; karar yetkileri gruplara verilemez. Satırı açınca kayıt salt okunur görünür; **Düzenle**, **Pasifleştir** veya **Sil** ile işlem yapın.
3. **Ünvanlar** sekmesinde **Yeni** ile kurum ünvanlarını tanımlayın.
4. **Kimlik politikası** sekmesinde ayarları değiştirip gerekçeyle taslak olarak kaydedin. Taslağı başka bir yetkili onaylar.
5. **Giriş sağlayıcıları** sekmesinde sağlayıcı ekleyin, gösterilen yönlendirme adresini sağlayıcıya kaydedin ve **Test et** ile bağlantıyı deneyin.

## Durumlar ne anlama gelir
- **Varsayılan / Onaylı politika:** geçerli politikanın kaynağı.
- **Taslak:** henüz geçerli olmayan, onay bekleyen değişiklik.
- **Gizli anahtar kayıtlı:** istemci sırrı saklı; değeri hiçbir zaman geri gösterilmez.

## Yapamazsınız / dikkat
- Kendi hazırladığınız politika taslağını onaylayamazsınız (dört göz ilkesi). Tek istisna: politika açıkça izin veriyorsa Sistem yöneticisi profili olan kişi; bu öz onay ayrıca kaydedilir. Bu ayar varsayılan olarak kapalıdır ve gemi/römorkör emniyet kararlarını, izinleri, insan onaylarını ve uzman kararlarını hiçbir zaman kapsamaz.
- Kendinizde olmayan bir yetkiyi gruba veremez, kendi yetkinizi grup yoluyla yükseltemezsiniz.
- Kullanılan kayıt silinemez: bir hesabın taşıdığı ünvan, üyesi, rolü veya yetkisi olan grup ve bağlı hesabı olan giriş sağlayıcısı. Bunları pasifleştirin.
- Başka bir kullanıcı olarak görüntüleme varsayılan olarak kapalıdır; açıksa gerekçe ve süre ister, salt okunurdur ve kaydedilir.

## Sorun olursa
- **Kayıt bu arada değişti:** güncel durumu yükleyip yeniden deneyin.
- **Sağlayıcı testi başarısız:** adres, istemci kimliği ve sırrı ile yönlendirme adresini kontrol edin.
- **E-posta gönderimi yapılandırılmamış:** giriş daveti ve sıfırlama bağlantısı gönderilemez; sistem yöneticisine başvurun.

## İlgili sayfalar
