<div align="center">

<img src="docs/icon-1024.png" width="120" alt="Meshmesh icon">

# Meshmesh · مشمش

**A little pet that lives on your desktop and types along with you.**
<br>
**حيوان أليف صغير بيعيش على الديسكتوب وبيكتب معاك.**

Windows 10/11 · macOS 11+

<img src="docs/characters.png" width="760" alt="Cat, lizard and crocodile — calm and angry">

</div>

---

## التثبيت

### ويندوز
افتح **PowerShell** (دوس على زرار Start واكتب PowerShell)، والزق السطر ده ودوس Enter:

```powershell
irm https://raw.githubusercontent.com/MustafaAswany/meshmesh/main/install.ps1 | iex
```

### ماك
افتح **Terminal**، والزق السطر ده ودوس Enter:

```bash
curl -fsSL https://raw.githubusercontent.com/MustafaAswany/meshmesh/main/install.sh | bash
```

أول مرة الماك هيطلب إذن **Accessibility** عشان الحيوان يشوف الكتابة:
System Settings ← Privacy & Security ← Accessibility ← فعّل Meshmesh.

> البرنامج بيحدّث نفسه لوحده لما ينزل إصدار جديد.

## بيعمل إيه

- **بيكتب معاك:** كل زرار تدوسه إيده بتدوس نفس الزرار وينوّر (وبالحرف العربي لو الكيبورد عربي).
- **بيمسك الماوس:** إيده اليمين بتحرك الماوس بتاعه مع حركتك، والكليك والسكرول بينوّروا.
- **عينيه بتتابع المؤشر** في أي حتة على الشاشة.
- **بيتعصب** لما تكتب كتير وبسرعة، وأول ما توقف بيهدى.
- **بينام** بعد دقيقة من غير حركة، **وبيتبسط** لو دوست على راسه وفضلت دايس.
- **3 أشكال:** قطة، سحلية، تمساح — ولكل شكل ألوان، ومعاهم 5 ألوان للكيبورد.
- **مكان الظهور:** فوق كل البرامج، أو على الديسكتوب بس.
- **قفل** (Ctrl+Alt+L على ويندوز، ⌘⌥L على ماك) يخلي الكليك يعدّي من خلاله.
- **وضع الخصوصية** بيخفي أسماء الزراير (وانت بتشارك الشاشة أو بتكتب باسورد).
- القايمة عربي وإنجليزي. كليك يمين على الحيوان أو أيقونته عشان تفتحها.

**الخصوصية:** الضغطات بتستخدم بس عشان تحرّك الإيدين. مفيش أي حاجة بتتسجل أو تتبعت لأي مكان. الاتصال الوحيد بالنت هو التشييك على تحديثات من GitHub.

---

## Install

**Windows** — open PowerShell and paste:
```powershell
irm https://raw.githubusercontent.com/MustafaAswany/meshmesh/main/install.ps1 | iex
```

**macOS** — open Terminal and paste:
```bash
curl -fsSL https://raw.githubusercontent.com/MustafaAswany/meshmesh/main/install.sh | bash
```
On first launch macOS asks for **Accessibility** access so the pet can see your typing.

Prefer a plain download? Grab `Meshmesh.exe` or `Meshmesh-mac.zip` from [Releases](https://github.com/MustafaAswany/meshmesh/releases/latest). The apps are not signed by Microsoft/Apple, so a browser download shows the usual "unknown app" warning; the install commands above avoid that.

Your keystrokes are only used to animate the paws. Nothing is logged or sent anywhere; the only network request is the update check against GitHub Releases.

## Releasing an update

1. Change the code (`windows/Meshmesh.cs`, `mac/Sources/*.swift`).
2. On GitHub: **Releases → Draft a new release**, type a new tag like `v1.0.1`, and press **Publish release**
   (or push the tag: `git tag v1.0.1 && git push origin v1.0.1`).
3. GitHub Actions builds both apps and publishes the release. Installed copies update themselves within a few hours (or right away from the menu → *Check for updates*).

## Building locally

- **Windows:** run `windows/build.bat` (uses the C# compiler that ships with Windows).
- **macOS:** run `mac/build.sh` (needs Xcode command line tools).

Made by Mustafa Alaswany.
