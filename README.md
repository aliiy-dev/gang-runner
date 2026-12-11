# 🏃 Gang Runner — Unity'da ochiq kodli endless runner

**Gang Runner** — Unity 6 (URP) da yozilgan 3 yo'lakli cheksiz yugurish (endless runner) o'yini. Bank o'g'irlangan, oq furgon pul sochib qochib ketyapti, ortidan politsiya — siz esa shahar ko'chalari bo'ylab yugurib, mashinalardan qochib, pul yig'asiz.

Loyiha **to'liq ochiq kodli va bepul**. Unity o'rganayotganlar, o'z runner o'yinini qilmoqchi bo'lganlar kodni o'qib, o'zgartirib, o'z o'yiniga asos qilib olishi mumkin.

> English summary is at the bottom.

---

## ✨ Nimalar bor

- 3 yo'lakli yugurish: yo'lak almashtirish, sakrash, sirpanish
- Chorrahalar (har ~600 m): chapga / o'ngga burilish tanlovi
- Tirbandlik: sedan, avtobus, tramvay, yuk mashinalari, politsiya ta'qibi
- Pul dastalari, sovg'a qutilari, kuchaytirgichlar (power-up), taxta/velosiped
- Do'kon: taxtalar, yaxshilanishlar, personajlar (Rook va Jade), skinlar
- Profil: rekordlar, kunlik sovg'alar, missiyalar, sozlamalar (saqlanadi)
- **Mahalliy multiplayer (1–4 o'yinchi):** Windows o'yini LAN ichida kichik server ochadi, ekranda QR-kod chiqadi, do'stlar **telefon brauzeri orqali pult** bo'lib qo'shiladi (ilova o'rnatish shart emas). Ekran bo'linadi, 1200 m marraga poyga.
- O'zimiz yozgan shaderlar: toon, kontur (outline), "egilgan dunyo" (curved world), multfilm osmon
- Grafikaning deyarli hammasi kod orqali quriladi (runtime) — sahnani qo'lda yig'ish kerak emas

## 🎮 Boshqaruv

| Harakat | Klaviatura | Telefon pulti |
| --- | --- | --- |
| Yo'lak almashtirish | A / D yoki ← / → | Chapga / o'ngga surish |
| Sakrash | Space, W yoki ↑ | Yuqoriga surish |
| Sirpanish | S yoki ↓ | Pastga surish |
| Taxta / velosipedni ishlatish | E yoki B | Ikki marta bosish yoki BIKE tugmasi |
| Chorrahada burilish | Q — chap, R — o'ng | — |
| Pauza | Esc | — |
| Bosh menyudan boshlash | Enter | — |

## 🚀 Ishga tushirish

1. [Unity Hub](https://unity.com/download) o'rnating va **Unity 6000.6.2f1** (yoki yangiroq 6000.x) versiyasini qo'shing.
2. Repozitoriyani yuklab oling:
   ```bash
   git clone https://github.com/aliiy-dev/gang-runner.git
   ```
3. Unity Hub → **Add project from disk** → `gang-runner` papkasini tanlang.
4. Birinchi ochilishda Unity `Library/` papkasini yaratadi (bir necha daqiqa).
5. `Assets/Highway/Highway.unity` sahnasini ochib ▶ **Play** bosing.

Hech qanday qo'shimcha paket sotib olish yoki yuklab olish shart emas — barcha resurslar repoda bor.

## 🛠 Windows uchun .exe yig'ish

Unity menyusidan yoki buyruq satridan:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe" -batchmode -quit -buildTarget Win64 -projectPath . -executeMethod HighwayBuild.Windows
```

Natija: `Builds/Windows/GangRunner.exe`. WebGL uchun `HighwayBuild.WebGL` (multiplayer faqat Windows versiyada ishlaydi).

Test rejimlari (Windows o'yinga argument sifatida):
- `-highway-smoke <papka>` — UI va o'yin kadrlarini avtomatik suratga oladi, harakat/xarid/saqlashni tekshiradi
- `-highway-stress` — 4 ta 2.4 km yo'nalishni simulyatsiya qiladi
- `-highway-benchmark` — 70 soniyalik FPS o'lchovi

## 📁 Kod qayerda

| Fayl | Nima qiladi |
| --- | --- |
| `Assets/Highway/HighwayGame.cs` | O'yinning asosiy sikli, ochko, tezlik, holatlar |
| `Assets/Highway/HighwayWorld.cs` | Yo'l, binolar, tirbandlikni bo'laklab yaratish |
| `Assets/Highway/HighwayRoute.cs` | Chorrahalar va yo'nalish tanlash |
| `Assets/Highway/RunnerMotion.cs`, `RunnerAvatar.cs` | Personaj harakati va animatsiyasi |
| `Assets/Highway/HighwayMenus.cs` | Menyular, do'kon, profil |
| `Assets/Highway/PlayerProfile.cs` | Saqlash (pul, rekord, xaridlar) |
| `Assets/Highway/HighwayVersus.cs`, `PhoneServer.cs`, `QrCode.cs` | Mahalliy multiplayer, telefon pulti serveri, QR-kod |
| `Assets/Resources/Web/controller.html` | Telefon brauzeridagi pult sahifasi |
| `Assets/Resources/Art/*.shader` | Toon / outline / osmon / suv shaderlari |
| `Assets/Editor/` | Build skriptlari (`HighwayBuild`) |

## 📜 Litsenziya

- **Kod** (barcha `.cs`, `.shader`, `.hlsl`, `.html` fayllar) — [MIT](LICENSE). Bemalol ishlating, o'zgartiring, tijoratda ham.
- **3D modellar, teksturalar, ovozlar, musiqa, shrift** — har biri o'z muallifining litsenziyasi bilan (asosan CC0, ba'zilari CC BY 4.0, GPL, OFL). To'liq ro'yxat va mualliflar: [ASSET_LICENSES.md](ASSET_LICENSES.md). CC BY musiqasini ishlatsangiz, muallifni (Kevin MacLeod) ko'rsatishni unutmang.

## 🤝 Hissa qo'shish

Xato topsangiz yoki g'oyangiz bo'lsa — **Issue** oching yoki **Pull Request** yuboring. Loyihani o'z o'yiningizga asos qilib olsangiz, havola qoldirsangiz xursand bo'lamiz ⭐

---

## English

**Gang Runner** is an open-source 3-lane endless runner made with **Unity 6000.6.2f1 (URP)**. Features: lane switching / jump / slide, junction turns, traffic and police chase, shop with characters and skins, saved profile, custom toon/outline/curved-world shaders, and **local 1–4 player split-screen racing where friends join by scanning a QR code and using their phone browser as a controller**.

**Run it:** clone, add the folder in Unity Hub, open `Assets/Highway/Highway.unity`, press Play. No paid packages needed.
**Build:** `-executeMethod HighwayBuild.Windows` → `Builds/Windows/GangRunner.exe`.
**License:** code under [MIT](LICENSE); art/audio under their own licenses (mostly CC0) listed in [ASSET_LICENSES.md](ASSET_LICENSES.md).
