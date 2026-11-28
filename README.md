<div align="center">

<img src="docs/images/banner.png" alt="LR Steam Manager" width="100%">

<h3>Steam başarımlarını ve oynama sürelerini tek yerden yöneten sade ve hafif bir Windows uygulaması</h3>

<p>
  <a href="../../releases/latest"><img src="https://img.shields.io/badge/s%C3%BCr%C3%BCm-1.0.0-4c8dff?style=flat-square" alt="Sürüm"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d6?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-512bd4?style=flat-square" alt=".NET Framework 4.8">
  <img src="https://img.shields.io/badge/aray%C3%BCz-T%C3%BCrk%C3%A7e-e30a17?style=flat-square" alt="Arayüz Türkçe">
  <a href="LICENSE"><img src="https://img.shields.io/badge/lisans-MIT-22c55e?style=flat-square" alt="Lisans MIT"></a>
</p>

<p>
  <a href="../../releases/latest"><b>⬇️ İndir</b></a> ·
  <a href="#özellikler">Özellikler</a> ·
  <a href="#ekran-görüntüleri">Ekran görüntüleri</a> ·
  <a href="#kurulum">Kurulum</a> ·
  <a href="#kullanım">Kullanım</a> ·
  <a href="#sık-sorulan-sorular">SSS</a> ·
  <a href="#kaynaktan-derleme">Derleme</a>
</p>

</div>

---

**LR Steam Manager**, Steam kütüphanendeki oyunların başarımlarını açıp kilitlemeni, oyunları Steam'de oynanıyor gösterip oynama sürelerini artırmanı ve başarımların zamanını önceden planlamanı sağlayan ücretsiz ve açık kaynaklı bir masaüstü uygulamasıdır. Her şey bilgisayarındaki Steam istemcisi üzerinden yapılır; oyunları kurmana gerek yoktur.

- **Kurulum gerektirmez.** Tek bir `.exe` dosyasıdır.
- **Reklam, hesap ve veri toplama yoktur.** Steam şifren istenmez.
- **Arka planda çalışır.** Pencereyi kapatsan da işlemler sistem tepsisinde sürer. Uygulama kapansa bile işlemler kaldığı yerden devam eder.

<div align="center">
  <img src="docs/images/achievements.png" alt="Achievement Manager: oyunun başarımları, açma oranları ve toplu işlem" width="90%">
</div>

## Özellikler

### 🏆 Achievement Manager (Başarım Yönetimi)
- Kütüphaneden bir oyun seç ve tüm başarımlarını simgeleri, açıklamaları ve **dünya genelindeki açma oranlarıyla** gör.
- Tek bir başarımı satırdaki kilit düğmesiyle **anında aç ya da geri kilitle**.
- Birden fazla başarımı seçip **toplu işlem** yap.
- Başarımları ada göre ara, *Kilitli* / *Açık* olarak süz. Nadir başarımlar ayrıca işaretlenir.

### ⏱️ Game Time Manager (Oyun Süresi Yönetimi)
- Bir ya da birden fazla oyunu seç. Seçilen oyunlar Steam'de **oynanıyor görünür ve süreleri artar**.
- Üç süre türü vardır:
  - **Süre ekle:** Mevcut sürenin üzerine istediğin kadar ekler.
  - **Toplam süreye tamamla:** Oyunu yazdığın toplam süreye ulaşana kadar çalıştırır.
  - **Süresiz:** Sen durdurana kadar çalıştırır.
- İstersen her oyun için ayrı süre girebilirsin.
- **Oturumlar** sekmesinde eklenen ve kalan süre ile Steam'deki tahmini toplam süre canlı görünür. Oturumları duraklatabilir ya da durdurabilirsin.

### 📅 Manager Plan (Planlı Yönetim)
- Bir oyunun oynama süresini belirle ve her başarımın **planın kaçıncı saat ve dakikasında açılacağını** yaz.
- **Sırayla dağıt** ve **Nadirliğe göre** düğmeleri zamanları kendiliğinden dağıtır; yaygın başarımlar önce, nadir olanlar sonra açılır.
- **Steam görünürlüğü:**
  - **Açık:** Plan boyunca oyunu oynuyor görünürsün ve oynama süresi artar.
  - **Kapalı (gizli mod):** Oyun oturumu açılmaz; yalnızca zamanı gelen başarım eklenir.
- **Planlar** sekmesinde çalışan planlar zaman çizelgesi ve kayıtlarıyla görünür. Çizelgedeki bir işaretin üzerine gelince o başarımın ayrıntıları açılır.

### ⚡ Kolaylıklar
- **Sistem tepsisi menüsü:** Bağlı Steam hesabı, aktif planlar ve oturumlar tek tıkla görünür. Bir plana tıklamak paneli ilgili sayfada açar.
- **Kaldığı yerden devam:** Uygulama kapanırsa ya da bilgisayar yeniden başlarsa işlemler kaydedilir ve kaldığı yerden sürer.
- **Bildirimler:** Bir başarım açıldığında ve bir işlem bittiğinde bildirim gelir.
- **Yedekleme:** Planlarını, oturumlarını ve ayarlarını bir dosyaya aktarıp başka bir bilgisayarda içe aktarabilirsin.
- **Oyun ekleme:** Listede olmayan bir oyunu AppID ile ekleyebilirsin.
- **Kolay süre girişi:** Süre alanlarında ok tuşları değeri 1'er, <kbd>Shift</kbd> + ok tuşları 10'ar değiştirir.

### 🪶 Hafif
- Arayüz, Windows'ta hazır gelen **Microsoft Edge WebView2** ile uygulamanın kendi penceresinde çizilir. Yazı tipi dahil tüm arayüz dosyaları exe'nin içindedir; arayüz için internet bağlantısı gerekmez.
- Uygulama **hiçbir port açmaz** ve yerel web sunucusu çalıştırmaz.
- Her oyun bağlantısı küçük ve ayrı bir süreçte çalışır.
- Pencere kapalıyken arayüz işlemci kullanmaz; birkaç dakika kapalı kalırsa bellekten tamamen boşaltılır.

## Ekran görüntüleri

<table>
  <tr>
    <td width="50%"><img src="docs/images/home.png" alt="Ana Menü"><p align="center"><b>Ana Menü</b><br><sub>Bölümler ve aktif işlemler</sub></p></td>
    <td width="50%"><img src="docs/images/library.jpg" alt="Kütüphane"><p align="center"><b>Kütüphane</b><br><sub>Oyun seçimi, arama ve sıralama</sub></p></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/gametime.png" alt="Game Time Manager"><p align="center"><b>Game Time Manager</b><br><sub>Birden fazla oyun için süre ayarı</sub></p></td>
    <td width="50%"><img src="docs/images/sessions.png" alt="Oturumlar"><p align="center"><b>Oturumlar</b><br><sub>Çalışan oyunlar ve eklenen süre</sub></p></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/plan.png" alt="Manager Plan"><p align="center"><b>Manager Plan</b><br><sub>Başarımların zamanlarını planlama</sub></p></td>
    <td width="50%"><img src="docs/images/plans.png" alt="Planlar"><p align="center"><b>Planlar</b><br><sub>Zaman çizelgesi ve kayıtlar</sub></p></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/settings.png" alt="Ayarlar"><p align="center"><b>Ayarlar</b><br><sub>Tercihler, oyun ekleme ve yedekleme</sub></p></td>
    <td width="50%"></td>
  </tr>
</table>

<sub>Ekran görüntüleri örnek verilerle hazırlanmıştır.</sub>

## Kurulum

**Gereksinimler**
- Windows 10 veya Windows 11 (64 bit)
- Kurulu ve hesabına giriş yapılmış **Steam**
- .NET Framework 4.8 ve Microsoft Edge WebView2 (ikisi de Windows'ta hazır gelir. WebView2 eksikse uygulama bunu söyler ve indirme sayfasını açmayı önerir.)

**Adımlar**
1. [**Releases**](../../releases/latest) sayfasından son sürümün `.zip` dosyasını indir.
2. Zip'i bir klasöre çıkar (ör. `Belgeler\LR Steam Manager`).
3. Steam'i aç ve hesabına giriş yap.
4. `LRSteamManager.exe` dosyasını çalıştır. Ana Menü'nün sağ üstünde Steam hesabın ve **Steam açık** yazısı görünür.

> [!NOTE]
> Uygulama dijital olarak imzalanmadığı için Windows SmartScreen ilk açılışta **"Windows bilgisayarınızı korudu"** uyarısı gösterebilir. **Ek bilgi → Yine de çalıştır** ile açabilirsin. Kaynak kodun tamamı bu depodadır. İstersen exe'yi [kendin derleyebilirsin](#kaynaktan-derleme).

> [!IMPORTANT]
> Uygulama Steam ile konuşmak için Steam'in `steam_api64.dll` dosyasını kullanır. Bu dosya depoda yoktur; uygulama onu kütüphanendeki oyunların klasörlerinden kendiliğinden bulur. Bulamazsa herhangi bir oyunun klasöründeki `steam_api64.dll` dosyasını `LRSteamManager.exe`'nin yanına koy.

**Kaldırma:** Ayarlar'dan *Windows ile başlat* seçeneğini kapat, tepsi menüsünden **Çıkış**'ı seç ve exe'yi sil. Verileri de silmek istersen `%APPDATA%\LR Steam Manager` klasörünü kaldır.

## Kullanım

**Başarım açmak ya da kilitlemek**
1. Ana Menü'den **Achievement Manager**'ı aç.
2. Kütüphaneden oyunu seç. Başarımlar birkaç saniye içinde Steam'den güncellenir.
3. Tek bir başarım için satırdaki kilit düğmesine bas. Birden fazlası için satırları seçip üstteki **Aç** ya da **Kilitle**'ye bas.

**Oynama süresi eklemek**
1. **Game Time Manager**'ı aç ve bir ya da birden fazla oyun seç, ardından **Devam et**'e bas.
2. Süre türünü seç ve süreyi gir.
3. **Başlat**'a bas. Çalışan oyunlar **Oturumlar** sekmesinde görünür.

**Başarımları zamana yaymak**
1. **Manager Plan**'ı aç ve bir oyun seç.
2. Oynama süresini gir ve Steam görünürlüğünü seç.
3. Başarımlara zaman yaz ya da **Sırayla dağıt** / **Nadirliğe göre** düğmelerini kullan.
4. **Planı başlat**'a bas. İlerlemeyi **Planlar** sekmesinden izleyebilirsin.

> [!TIP]
> - Oynama süresi gerçek zamanlı işler: 10 saat eklemek 10 saat sürer. Bilgisayar uykudayken geçen süre sayılmaz.
> - Uzun işlemler için Ayarlar'dan *Windows ile başlat* seçeneğini açabilirsin.
> - Steam aynı anda en fazla 32 oyunun çalışmasına izin verir.

## Sık sorulan sorular

<details>
<summary><b>Başarımların kazanılma tarihi ne olur?</b></summary>

Tarihi Steam belirler; başarım hangi anda açılırsa kazanılma tarihi o an olur. Belirli bir zamana yaymak için Manager Plan'ı kullanabilirsin.
</details>

<details>
<summary><b>Başarım listesini açınca oyun birkaç saniye "oynanıyor" görünüyor. Neden?</b></summary>

Steam başarımları yalnızca "oyun" olarak bağlanan bir programdan kabul eder. Bu yüzden başarım listesini okurken ve başarım açarken birkaç saniyelik bir bağlantı kurulur. Steam bu bağlantıyı yaklaşık 1 dakikalık oynama olarak kaydedebilir.
</details>

<details>
<summary><b>Steam kapanırsa ne olur?</b></summary>

İşlemler bekler ve Steam yeniden açılınca kendiliğinden devam eder.
</details>

<details>
<summary><b>Steam profilimde hangi oyun görünür?</b></summary>

Birden fazla oyun çalışırken profilinde yalnızca en son başlatılan oyun görünür, ama süre çalışan tüm oyunlara işler. Gizli moddaki planlar hiç oyun oturumu açmaz.
</details>

<details>
<summary><b>Hesabım için güvenli mi?</b></summary>

Uygulama Steam şifreni istemez, oyun dosyalarına dokunmaz ve yalnızca Steam'in resmi istemci kütüphanesini kullanır. Yine de VAC korumalı çok oyunculu oyunlarda başarımlarla oynamak önerilmez. Ayrıntılar için [Yasal uyarı](#yasal-uyarı) bölümüne bak.
</details>

<details>
<summary><b>Uygulama internete ne gönderiyor?</b></summary>

Uygulamanın kendisi kullanım verisi toplamaz ve hiçbir yere göndermez. İnternete yalnızca Steam'in herkese açık sunucularına bağlanır: oyun kapakları, başarım simgeleri ve genel açma oranları için. Arayüzün yazı tipi exe'nin içindedir.

Başarım ve oynama süresi işlemleri bilgisayarındaki Steam istemcisi üzerinden yapılır.
</details>

<details>
<summary><b>Verilerim nerede saklanıyor?</b></summary>

Planlar, oturumlar, ayarlar ve log `%APPDATA%\LR Steam Manager` klasöründe tutulur. Ayarlar'daki **Veri klasörünü aç** düğmesi bu klasörü açar.
</details>

## Kaynaktan derleme

Visual Studio ya da başka bir araç gerekmez. Derleme, Windows'ta hazır gelen .NET Framework C# derleyicisiyle yapılır ve hiçbir şey indirilmez.

```powershell
git clone <bu deponun adresi>
cd LR-Steam-Manager
powershell -ExecutionPolicy Bypass -File build.ps1
```

Çıktı `dist\LRSteamManager.exe` dosyasıdır. Derleme sırasında:
- İkonlar ve web logosu `assets\logo.png` dosyasından üretilir.
- `src\web` klasöründeki tüm dosyalar exe'nin içine gömülür.

**Geliştirme seçenekleri**

| Parametre | Açıklama |
|---|---|
| `--webroot <src\web yolu>` | Arayüz dosyalarını yeniden derlemeden diskten okur |
| `--data <klasör>` | Verileri başka bir klasörde tutar; bu kopya normal uygulamanın yanında ayrı çalışır (test için) |
| `--devtools` | WebView2 geliştirici araçlarını açar |
| `--no-ui` | Pencereyi açmadan, tepside başlatır |

<details>
<summary><b>Proje yapısı</b></summary>

| Yol | İçerik |
|---|---|
| `src/Program.cs` | Giriş noktası, tek kopya denetimi, tepsi uygulaması |
| `src/Window.cs` | WebView2 penceresi ve istek yakalama |
| `src/PanelHost.cs` | Arayüzün istekleri: sayfa dosyaları, API ve oyun görselleri (ağ sunucusu yoktur) |
| `src/Engine.cs` | Zamanlayıcı: oturumları ve planları yürütür, başarımları zamanında açar |
| `src/Worker.cs` | Her oyun için ayrı süreçte çalışan Steam bağlantısı (`steam_api64.dll`) |
| `src/Library.cs`, `src/Vdf.cs` | Ayarlar; Steam kütüphanesini, oynama sürelerini ve başarım şemalarını okuma |
| `src/SteamEnv.cs` | Steam'in kurulum yolu, hesap ve çalışma durumu; `steam_api64.dll` bulma |
| `src/Backup.cs` | Dışa ve içe aktarma |
| `src/TrayMenu.cs` | Sistem tepsisi menüsü |
| `src/Util.cs` | JSON, log ve süre yardımcıları |
| `src/web/` | Arayüz: HTML, CSS, JavaScript modülleri ve Inter yazı tipi |
| `assets/logo.png` | Uygulama logosu (ikonlar bundan üretilir) |
| `build.ps1` | Derleme betiği |

</details>

## Katkıda bulunma

Hata bildirimleri, öneriler ve pull request'ler memnuniyetle karşılanır.

- **Hata bildirimi:** [Issues](../../issues) sayfasından *Hata bildirimi* şablonuyla yeni bir kayıt aç.
- **Kod katkısı:** Depoyu fork'la, değişikliğini yap ve `build.ps1` ile derlenip çalıştığını doğrula. Ardından bir pull request aç. Kod, Windows'taki yerleşik derleyiciyle derlenebilmesi için C# 5 sözdizimiyle yazılır.

## Yasal uyarı

LR Steam Manager, Valve Corporation ya da Steam ile bağlantılı değildir ve onlar tarafından onaylanmamıştır. Steam ve Steam logosu Valve Corporation'ın ticari markalarıdır.

Başarımları ve oynama sürelerini değiştirmek bazı oyunlarda ve topluluklarda hoş karşılanmayabilir. VAC korumalı çok oyunculu oyunlarda kullanılması önerilmez. Uygulamayı kullanmanın sorumluluğu ve riski tamamen kullanıcıya aittir. Steam Abonelik Sözleşmesi'ne uymak kullanıcının sorumluluğundadır.

## Teşekkürler

| Proje | Kullanım | Lisans |
|---|---|---|
| [Inter](https://github.com/rsms/inter) | Arayüz yazı tipi (exe'ye gömülü) | SIL OFL 1.1 |
| [Microsoft Edge WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) | Arayüzün çizildiği bileşen | Microsoft |
| [Steamworks API](https://partner.steamgames.com/doc/sdk/api) | Steam ile iletişim (`steam_api64.dll`, depoda bulunmaz; oyun klasörlerinden kullanılır) | Valve |

## Lisans

Bu proje [MIT Lisansı](LICENSE) ile lisanslanmıştır. Inter yazı tipi kendi lisansıyla ([OFL](src/web/fonts/OFL.txt)) dağıtılır.

---

<details>
<summary><b>🇬🇧 English</b></summary>

**LR Steam Manager** is a free, open-source Windows app for managing Steam achievements and playtime. It works through your local Steam client and never asks for your password. The user interface is in Turkish.

- **Achievement Manager:** View any game's achievements with global unlock rates. You can unlock or re-lock them one by one or in bulk.
- **Game Time Manager:** Show one or more games as running on Steam and add playtime, either by adding a duration, filling up to a target total, or running until stopped.
- **Manager Plan:** Set a play duration and schedule when each achievement unlocks. You can distribute the times automatically, in order or by rarity. An optional silent mode skips the game session.
- **Background operation:** It runs from the system tray, resumes after restarts, sends notifications and supports backup and restore.

**Install:** Download the latest `.zip` from [Releases](../../releases/latest), extract it and run `LRSteamManager.exe` while Steam is running. It requires Windows 10/11 with WebView2, which is built in.

**Build:** Run `powershell -ExecutionPolicy Bypass -File build.ps1`. It uses the C# compiler that ships with Windows.

Not affiliated with Valve or Steam. Use at your own risk, and avoid VAC-protected multiplayer games. Licensed under the [MIT License](LICENSE).
</details>

<div align="center">
<sub>LR Steam Manager beğendiysen depoya ⭐ vererek destek olabilirsin.</sub>
</div>
