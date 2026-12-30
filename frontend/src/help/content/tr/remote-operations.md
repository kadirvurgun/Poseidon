---
key: remote-operations
title: Uzaktan operasyon
roles: [DPA, Shore Operations, Master]
permissions: [remoteops.read, remoteops.write, remoteops.configure]
related: [vdr, ais-map, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Uzaktan yönetilen veya yarı otonom bir geminin **uzaktan operasyon profilini**, **operasyon olay günlüğünü** ve bir kişinin ilgilenmesi gereken durumların **müdahale kuyruğunu** tutar. POSEIDON kaydeder ve kuyruğa koyar; gemiyi kontrol etmez, gemiye veya uzaktan operasyon merkezine komut göndermez.

## Kim kullanır
- **Şirket emniyet yöneticisi (DPA) ve ofis operasyon ekibi:** profili hazırlar, onaylar ve kuyruğu izler.
- **Uzaktan operasyon merkezi personeli ve kaptan:** operatör notu ve beyan edilen mod veya kontrol değişimi kaydeder, müdahaleleri üstlenir ve çözer.

## Başlamadan önce
- Gemi için onaylı bir profil yoksa özellik kapalıdır; sayfa bunu "Yapılandırılmadı" olarak gösterir.
- Profili `remoteops.configure` yetkisi olan bir kişi hazırlar; **başka** bir kişi onaylar.
- Olay ve müdahale işlemleri için `remoteops.write` yetkisi gerekir.

## Adım adım
1. Gemiyi seçin.
2. **Yeni profil taslağı** ile işletme sınıfını, merkez bilgilerini, müdahaleyi otomatik açan olayları (bağlantı kesildi, alarm verildi), alarm sınıflarını ve yanıt süresini girin; taslağı kaydedin.
3. Başka bir yetkili kişi taslağı açar ve **Taslağı onayla**yı seçer.
4. Olay günlüğünde **Olay kaydet** ile operatör notu veya beyan edilen mod/kontrol değişimi girin.
5. Özelliği kapatmak için **Kapat (profili emekliye ayır)** ile bir kapatma taslağı hazırlayın; başka bir yetkili kişi **Kapatmayı onayla**yı seçince sayfa Yapılandırılmadı olur.
6. Müdahale kuyruğunda bir satırı açın, **Üstlen**i seçin; sonra gerekçe ve yapılan işi yazarak **Çöz** veya gerekçe ve devralanı yazarak **Devret**.

## Durumlar ne anlama gelir
- **Yapılandırılmadı:** onaylı profil yok; olay veya müdahale kaydedilemez.
- **Onay bekliyor:** taslak ikinci kişinin onayını bekliyor; özellik hâlâ kapalı.
- **Profil onaylı:** kayıt açık. Sınıf ve merkez bilgileri müşterinin beyanıdır, doğrulanmamıştır.
- **Açık / Üstlenildi / Çözüldü / Devredildi:** müdahalenin durumu. **Süresi geçti** yanıt süresi dolmuş canlı müdahaleyi gösterir.

## Yapamazsınız / dikkat
- Kendi hazırladığınız taslağı onaylayamazsınız.
- Bağlantının geri gelmesi veya kaynağın alarmı temizlemesi müdahaleyi kapatmaz; yalnız not düşer.
- Müdahaleyi yalnız üstlenen kişi çözer veya devreder. YZ ve başkası adına açılmış oturumlar karar veremez.
- Olaylar düzeltilmez; düzeltme yeni bir olaydır.

## Sorun olursa
- **Kayıt değişti uyarısı:** başka biri aynı anda işlem yaptı; **Yeniden yükle**yi seçip adımı tekrarlayın.
- **Yapılandırılmadı hatası:** önce profilin onaylanması gerekir.
- **Çevrimdışı:** bağlantı gelince yeniden deneyin.

## İlgili sayfalar
