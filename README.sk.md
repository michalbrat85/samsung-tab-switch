# Samsung Tab Switch

[English version](README.md)

Cez **Alt+Tab** sa vo Windows 11 môžeš prepínať medzi kartami Samsung Browsera aj ostatnými aplikáciami. Ak si naposledy pracoval s kartou prehliadača a tabuľkou v Exceli, krátke Alt+Tab ťa prenesie do Excelu. Druhým stlačením sa vrátiš na tú istú kartu.

## Stiahnutie a spustenie

1. Na stránke repozitára otvor **Releases** a vyber najnovšie vydanie.
2. V časti **Assets** stiahni `SamsungTabSwitch-2.3.0-windows.zip`. Rozbaľ ho do priečinka, v ktorom chceš aplikáciu používať, a spusti `SamsungTabSwitch.exe`.
3. Otvor aspoň dve karty v jednom okne Samsung Browsera a vyskúšaj Alt+Tab. Nastavenia otvoríš pravým kliknutím na modrú ikonu aplikácie pri hodinách. Ak ju nevidíš, klikni na šípku pri hodinách.

Rozbalenú aplikáciu môžeš skopírovať aj na iný počítač s Windows 11. Okná Samsung Browsera rozpoznáva cez systémové rozhrania Windows. Jazyk a spúšťanie po prihlásení si nastavíš osobitne pre každý účet. Automatické spúšťanie zapneš voľbou **Spúšťať po prihlásení**. Pri aktualizácii vyber v ponuke **Ukončiť** a nové vydanie rozbaľ do rovnakého priečinka.

## Klávesové skratky

| Čo chceš urobiť | Skratka |
| --- | --- |
| Vrátiť sa na predchádzajúcu kartu alebo do aplikácie | Krátko stlač Alt+Tab |
| Zobraziť vodorovný prehľad | Po stlačení Tab podrž Alt |
| Prejsť dopredu alebo dozadu | Drž Alt a stláčaj Tab alebo Shift+Tab |
| Prejsť medzi náhľadmi | V otvorenom prehľade použi šípky |
| Potvrdiť výber | Pusť Alt, stlač Enter alebo klikni na náhľad |
| Ponechať prehľad otvorený aj po pustení Alt | Ctrl+Alt+Tab (použi ľavý Alt) |
| Zrušiť výber a zostať na mieste | Esc |

Ak aplikáciu vypneš alebo žiadne okno Samsung Browsera nemá aspoň dve rozpoznané karty, Alt+Tab obslúži Windows. Počet rozpoznaných kariet uvidíš v ponuke pri hodinách.

## Jazyk

Klikni pravým tlačidlom na ikonu pri hodinách. V ponuke **Jazyk** alebo **Language** vyber **Slovenčina (SK)** alebo **English (EN)**. Pri prvom spustení sa slovenčina zvolí na slovenskom Windowse a angličtina pri ostatných jazykoch systému. Zmena platí okamžite a aplikácia si ju zapamätá pre tvoj účet.

## Náhľady kariet

Windows dokáže zobraziť živé náhľady okien aplikácií. Pre kartu prehliadača na pozadí používa prepínač snímku z chvíle, keď bola karta zobrazená. Kartu, ktorú práve vidíš, označí ako **Zobrazená karta**.

Pri podržaní Alt+Tab v okne Samsung Browsera začne aplikácia pripravovať chýbajúce náhľady zobrazených kariet. Na okamih ich vyberie za prepínačom, aby ich prehliadač vykreslil. Snímky sa zobrazujú priebežne. Krátke stlačenie tento krok preskočí. Ak chceš pripraviť chýbajúce náhľady vopred, prejdi do požadovaného okna Samsung Browsera a v ponuke pri hodinách vyber **Pripraviť náhľady kariet**. Prehliadač na okamih zobrazí jednotlivé karty a po dokončení sa vráti na pôvodnú, ak je okno stále aktívne. Každé okno sa pripravuje samostatne. Prípravu môžeš prerušiť klávesom **Esc**. Kým snímka nie je dostupná, môžeš pri karte vidieť ikonu aplikácie.

Prepínač uchováva najviac 64 snímok v pamäti. Po ukončení sa vymažú. Šetrenie energie vo Windows pozastaví vytváranie nových snímok. Aplikácia sleduje zmeny pomocou udalostí systému a neposiela údaje cez sieť.

## Zostavenie zo zdrojového kódu

Vo Windows 11 otvor PowerShell v koreňovom priečinku repozitára a spusti príkaz

```powershell
.\Build.ps1
```

Skript použije kompilátor jazyka C# a knižnice .NET Framework vo Windows. Vytvorí súbor `bin\SamsungTabSwitch.exe` s oboma ikonami aplikácie. Zostavenie nevyžaduje balíky NuGet.

## Poďakovanie

Aplikáciu zverejnil **Michal Brat** a bola pripravená za pomoci **ChatGPT**. Ide o nezávislý projekt bez prepojenia so spoločnosťami Samsung a Microsoft.

## Testy

Na pracovnej ploche Windows spusti z PowerShellu `tests\Test.ps1`. Test otvorí dočasné okná a dve lokálne HTML stránky. Skontroluje opakované Alt+Tab po ručnej zmene karty, farby zobrazené priamo v prepínači a obnovenie karty aj aktívneho okna po snímaní. Testovací prehliadač používa systémové ovládacie prvky kariet. Rozhranie prístupnosti Samsung Browsera sa môže líšiť podľa verzie.

## Licencia

[The Unlicense](LICENSE) umožňuje ďalšie použitie bez uvedenia mena. Spustiteľný súbor je nepodpísaný. Microsoft Defender SmartScreen preto môže zobraziť upozornenie. [Ako funguje SmartScreen](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)
