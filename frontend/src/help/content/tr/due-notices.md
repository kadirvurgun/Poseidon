---
key: due-notices
title: Süre hatırlatmaları
roles: [Tenant Admin, Shore Operations]
permissions: [config.read, config.draft, config.approve]
related: [certificate-command-center, crew-competence, emergency-readiness, training-plan, management-of-change, account]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Gemi sertifikası, personel sertifikası, talim, planlı eğitim veya geçici değişikliğin süresi dolarken kime, kaç gün önce ve hangi yoldan haber verileceğini belirlersiniz. POSEIDON kayıtları kendisi kontrol eder ve kuralın her adımında her kişiye bir kez haber verir.

## Kim kullanır
- **Şirket yöneticisi:** kuralları yazar ve teslim durumuna bakar.
- **Onay yetkisi olan ikinci kişi:** kuralı onaylar veya geri çeker.
- **Oturum açan herkes:** kendi hatırlatmalarının yolunu **Hesabım > Hatırlatmalar** bölümünde seçer.

## Başlamadan önce
- Kuralları görmek şirket ayarlarını okuma yetkisi ister; yazma ve onaylama iki ayrı yetkidir.
- Bir sürümü yazan kişi onu onaylayamaz.
- E-posta yalnız işletmen bir e-posta sunucusu ayarladıysa çalışır. Ayarlı değilse sayfa bunu söyler.

## Adım adım
1. **Yeni** seçin; kuralın adını ve süresi dolan kaydı girin.
2. Bitişten kaç gün önce haber verileceğini girin, örneğin 90, 60, 30. Düğme öneriyi doldurur; sayılara şirketiniz karar verir.
3. Kime haber verileceğini seçin. Hatırlatma daha sonra başkasına da ulaşmalıysa sonraki rolü ve gün sayısını da seçin.
4. Haber yollarını seçin; hatırlatmanın zorunlu olup olmadığını ve kuralın onaydan sonra kullanılıp kullanılmayacağını yanıtlayın. Taslağı kaydedin.
5. Başka bir kişi taslağı açar, gerekçe yazar ve **Onayla** seçer.
6. Onaylı kuralı değiştirmek için **Düzenle** seçin. Yeni taslak açılır; taslak onaylanana kadar onaylı sürüm çalışır.
7. Oluşan her hatırlatmayı ve sonucunu görmek için **Teslim durumu** seçin. Gemiye, kayıt türüne veya duruma göre süzün.

## Durumlar ne anlama gelir
- **Taslak:** hiçbir şey göndermez. Kayıt, nelerin eksik olduğunu yazar.
- **Onaylı:** kural düzenli olarak kontrol edilir. "Kapalı" yazıyorsa şirket hiçbir şey göndermeyen bir sürümü onaylamıştır.
- **Geri çekilmiş:** artık hiçbir şey göndermez.
- **Tarih yok: gözden geçirin:** kayıtta tarih yoktur. Bu, her şeyin yolunda olduğu anlamına gelmez; birinin bakması gerekir.
- **Haber verilecek kimse yok:** seçilen rolde kaydı okuyabilen kimse yoktur. Biri okuyabildiği anda hatırlatma gönderilir.
- **Gönderilmedi: e-posta ayarlı değil:** ileti bu sunucudan çıkmamıştır.
- **Bildirim kutusunda:** hatırlatma kişinin uygulama içi bildirimlerindedir.
- **Sunucuya iletildi:** e-posta sunucusu iletiyi kabul etmiştir. İletinin ulaştığını veya okunduğunu kanıtlamaz.
- **Kayıt okunamıyor:** kaydın saklanan metni bozuktur; tarihi bilinmez ve birinin bakması gerekir.
- **Gizli:** hatırlatmanın oluştuğunu görebilirsiniz ama kaydın kendisini okuma yetkiniz yoktur.

## Yapamazsınız / dikkat
- Hatırlatma hiçbir şeyi uzatmaz, yenilemez veya onaylamaz.
- Kayda erişimi olmayan kişiye hatırlatma gitmez. İletide yalnız kayıt türü, gemi, tarih ve bağlantı bulunur.
- Zorunlu hatırlatma uygulama içinde kapatılamaz.
- Yeni bir bitiş tarihi, örneğin yenileme sonrası, hatırlatmaları yeniden başlatır.
- **Şirket yükseltme kuralları (Tanımlar › Bildirim yükseltme kuralları):** bir kaydın hiçbir kuralında sonraki rol yoksa, o tür (veya tüm türler) için yürürlükteki bir şirket yükseltme kuralı hatırlatmayı bekleme süresi dolunca ve kimse hatırlatmayı açmamışsa kayıt ve bitiş tarihi başına bir kez kendi rolüne veya kişisine iletir (süresi geçmiş veya tarihsiz kayıt açılmış olsa da iletilir). Yalnız kaydı okuyabilen kişilere haber verilir; aksi halde teslim durumu hedef kaydı okuyabilene kadar **Kimseye haber verilemedi · şirket kuralıyla iletildi** gösterir. Zorunlu veya süresi geçmiş hatırlatma kritik, diğerleri uyarı sayılır.
- Sonraki role, kayıt ve bitiş tarihi başına bir kez haber verilir. Süre hatırlatma oluştuğunda başlar; ilk rolde kimse olmasa veya kişiler hatırlatmayı kapatmış olsa da işler. Birine gerçekten ulaşan ilk hatırlatma süreyi bir kez yeniden başlatır; sonrakiler başlatmaz.
- Günler, onaylı şirket takviminin saat dilimine göre, takvim yoksa UTC’ye göre sayılır. Sayfa hangisinin geçerli olduğunu yazar.

## Sorun olursa
- **Onayla düğmesi kapalı:** düğmenin üstündeki satırı okuyun; bir bilgi eksiktir veya bu sürümü siz yazmışsınızdır.
- **Kimse e-posta almıyor:** bu sayfadaki e-posta notuna ve teslim durumuna bakın. Kişinin doğrulanmış e-posta adresi de olmalıdır.
- **Kuralı başka biri değiştirdi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
