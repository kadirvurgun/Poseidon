---
key: platform-admin
title: Kiracı ve platform yönetimi
roles: [Platform Operator]
permissions: [platform.tenant.read, platform.tenant.manage]
related: [identity-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa POSEIDON kurulumunun nasıl çalıştığını belirler: **çok kiracılı (SaaS)** ya da **tek kiracılı (kurum içi kurulum)**. Ayrıca varsayılan kiracıyı ve kiracı listesini yönetir.

## Kim kullanır
- Yalnız platform işletmecisi (kurulumu yöneten ekip).

## Başlamadan önce
- Çok kiracılı modda kullanıcılar giriş ekranında kuruluş kodunu girer; kiracı yönetimi açıktır.
- Tek kiracılı modda kuruluş alanı gösterilmez ve ikinci bir kiracı oluşturulamaz.

## Adım adım
1. Geçerli modu ve açıklamasını okuyun.
2. Modu değiştirmek için yeni modu seçip onaylayın. Tek kiracılı moda geçiş yalnız tek bir etkin kiracı varken yapılabilir.
3. Varsayılan kiracıyı seçip kaydedin.
4. Çok kiracılı modda kiracı listesinde **Yeni** ile kod ve ad girerek kiracı oluşturun; bir kiracıyı açıp **Düzenle** ile adını veya durumunu değiştirin.

## Durumlar ne anlama gelir
- **Çok kiracılı (SaaS):** birden çok kuruluş aynı kurulumu, birbirinden yalıtılmış olarak kullanır.
- **Tek kiracılı (kurum içi):** kurulum tek bir kuruluşa aittir.

## Yapamazsınız / dikkat
- Kiracı bu sayfadan silinmez; verisi ayrı bir saklama ve imha süreciyle yönetilir. Artık kullanılmayan kiracıyı devre dışı bırakın.
- Birden fazla kiracı varken tek kiracılı moda geçilemez.
- Kiracılar arasındaki yalıtım her iki modda da sunucu tarafından uygulanır.

## Sorun olursa
- **Tek kiracılı modda kiracı oluşturulamaz:** önce çok kiracılı moda geçin.
- **Birden fazla kiracı var:** tek kiracılı moda geçmeden önce fazla kiracıları devre dışı bırakın.

## İlgili sayfalar
