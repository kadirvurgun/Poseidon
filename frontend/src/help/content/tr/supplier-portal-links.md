---
key: supplier-portal-links
title: Tedarikçi portalı
roles: [Purchasing, Management]
permissions: [supplier.portal.manage, purchase.read]
related: [supplier-master, purchase-rfqs, finance-invoices, finance-settings]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir tedarikçiye, teklif isteklerinize teklif ve siparişlerinize fatura gönderebileceği süreli bir bağlantı verir ve gönderdiklerine karar verirsiniz. Tedarikçi bağlantıyla herkese açık **Tedarikçi portalı** sayfasını açar; hesap gerekmez.

## Kim kullanır
- **Tedarikçi portalı yetkisi olan kişi:** bağlantı oluşturur ve iptal eder, tedarikçilerin gönderdiğini kabul veya reddeder.
- **Tedarikçi:** bağlantıyı açar, açık teklif isteklerini ve siparişlerini görür, teklif veya fatura gönderir.

## Başlamadan önce
- **Finans ayarları** sayfasında portal bağlantı süresini onaylatın. Onsuz bağlantı oluşturulamaz.
- Tedarikçi **Tedarikçiler** sayfasında kayıtlı olmalıdır.

## Adım adım
1. **Bağlantılar** sekmesinde **Portal bağlantısı oluştur**u seçin; tedarikçiyi, gün sayısını ve teklif, fatura veya ikisini birden gönderip gönderemeyeceğini seçin.
2. Görünen adresi kopyalayıp tedarikçiye kendiniz gönderin. Yalnız bir kez gösterilir.
3. Tedarikçi adresi açar. Bağlantı # işaretinden sonraki kısımdan okunur ve adresle sunucuya gönderilmez.
4. **Gönderilenler** sekmesinde geleni açın. Bir teklifi kabul etmek onu teklif isteğine kaydeder; bir faturayı kabul etmek, kontrol edip onaya göndereceğiniz bir fatura taslağı oluşturur.
5. Gönderilen yanlışsa gerekçeyle reddedin. Artık çalışmaması gereken bir bağlantıyı gerekçeyle iptal edin.

## Durumlar ne anlama gelir
- **Bağlantı: Geçerli, Süresi doldu, İptal edildi.**
- **Gönderilen: Karar bekliyor:** henüz sayılmaz.
- **Kabul edildi:** teklif veya fatura taslağı oldu.
- **Reddedildi:** kayıt için saklanır; tedarikçi gerekçeyi görür.

## Yapamazsınız / dikkat
- Bir bağlantı yalnız oluşturulduğu tek tedarikçi için ve yalnız bitiş tarihine kadar geçerlidir. Her an iptal edilebilir.
- Bağlantı sırrının yalnız parmak izi (hash) saklanır; adres yeniden gösterilemez. Kaybolursa yeni bağlantı oluşturun.
- Tedarikçinin gönderdiği, yalnız şirketinizden bir kişi kabul ettikten sonra sayılır.
- Bir faturayı kabul eden kişi onun kaydedeni sayılır ve onu ödeme için onaylayamaz.
- Geçersiz, süresi dolmuş veya iptal edilmiş bir bağlantı tedarikçiye tek ve tarafsız bir mesaj gösterir; hangisi olduğunu söylemez.

## Sorun olursa
- **Bağlantı süresi ayarlanmadı:** **Finans ayarları**nı onaylatın.
- **Tedarikçi bağlantının çalışmadığını söylüyor:** geçerli olup olmadığına bakın; gerekirse yenisini oluşturun.
- **Teklif isteği kapalı veya sipariş faturalanamaz:** tedarikçi onun için gönderim yapamaz.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
