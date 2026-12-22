# Teyvat Atlas pro Windows

[**Stáhnout instalátor pro Windows 10 a 11 (x64)**](https://github.com/Benny-xD/Teyvat-Atlas/releases/latest/download/Teyvat-Atlas-Setup.exe) · [Přehled vydání](https://github.com/Benny-xD/Teyvat-Atlas/releases)

## Přání a LIVE ve verzi 0.14.0

- V **Přání** vyber typ banneru. Nech ve hře otevřenou první stránku anglické historie **Wish → History** v okně bez okrajů. Zastav navigaci LIVE. V Atlasu zvol **Načíst ze hry → Načíst automaticky** a vrať se do hry. Atlas rozpoznává text lokálně a kliká na šipku další stránky vybraného banneru. Nech myš v klidu. Přepnutím z okna hry nebo podržením Esc čtení přerušíš. Pro další typ banneru postup zopakuj.
- Před uložením zkontroluj UID, banner, poslední stránku, počet řádků a čas. Při nejasném výsledku můžeš přepnout na ruční listování nebo načíst snímky. Samotné UID historii nedoplní. Pokud označíš v **Statistikách** výsledky 50/50, Atlas spočítá bilanci bez záruk a neznámých výsledků.
- **Sken zásob** rozpoznává počty Primogemů a Fate vpravo nahoře na obrazovce Wish. Druh Fate určíš podle banneru. Zkontroluj obě hodnoty. **Simulátor banneru** porovnává šanci dnes a v poslední den banneru při zadaném příjmu. Jde o odhad s modelovaným soft pity. Není to předpověď jednotlivých přání.
- Přes **LIVE → Překrytí** přetáhni radar, text, šipku nebo fotografii a nastav velikost i krytí. Viditelnost zapínáš v **Navigaci**. V **Ovládání** vyber automatickou kalibraci. Když se nepodaří najít kruh minimapy, Atlas použije výchozí polohu. Vlastní výřez zůstává k dispozici.

## První instalace

1. Stáhni soubor **Teyvat-Atlas-Setup.exe** a spusť ho ve Windows. Obsahuje Atlas, grafiku a vlastní Node.js. Žádné dřívější vydání nepotřebuješ.
2. Dokonči instalaci pro svůj účet Windows a otevři Teyvat Atlas z nabídky Start. Na starším počítači nejdřív ukonči starou verzi v nabídce u hodin.
3. Pro výbavu a postavy přidej herní UID. Přihlášení ke GitHubu není potřeba. Podklady pro offline mapu se při prvním spuštění stahují zvlášť. Ostatní části aplikace můžeš používat už během stahování.

Instalátor zatím nemá podpis vydavatele pro Windows. Stahuj ho z tohoto repozitáře. Aplikace běží na místní adrese 127.0.0.1 v okně Edge nebo Chromu. Přenos dat ze staršího počítače je možný přes zálohu profilu v Nastavení.

## Aktualizace

Atlas kontroluje veřejná vydání při otevření a každých 30 minut s aktivním oknem. Po návratu do aplikace doplní zmeškanou kontrolu. Až se objeví nová verze, vyber **Aktualizovat** nebo **Později**. Ruční kontrolu a předvolby najdeš v **Nastavení → Aktualizace aplikace**. Ve spodní liště vidíš číslo verze, stav a čas kontroly, novinky i přepínač automatické kontroly.

Soubor `.atlas` je pro aktualizace uvnitř aplikace. Před instalací se ověří jeho kontrolní součet a podpis. V Nastavení se můžeš vrátit k předchozímu vydání, pokud je v počítači k dispozici. Samostatný instalátor obsahuje i spouštěč a běhové prostředí, které samotná aktualizace aplikace nemění.

Účty, profily a mapová data zůstávají mimo tento repozitář. Při kontrole aktualizací Atlas neposílá na GitHub tvoje herní UID. 

## HoYoLAB

Pokud jsi Atlas používal před 0.7.1, pro přihlašovací okno jednou ukonči starou aplikaci u hodin a použij instalátor výše. V profilu zvol **Přihlásit přes HoYoLAB**. V okně Microsoft Edge WebView2 se přihlas na oficiálním webu HoYoLABu a vyber herní účet. Klikni na **Načíst postavy**. Pokud přehled neukazuje UID, můžeš jej napsat nahoře. Zkontroluj UID a počty před uložením.

Okno používá vlastní profil WebView2 pro web HoYoLABu. Atlas přebírá jen herní údaje po potvrzení, hesla ani cookies neimportuje. Dostupnost údajů závisí na Battle Chronicle. Prohlížeč může přihlášení uchovat. Pokud se přihlášení v okně nedaří, otevři v profilu návod pro doplněk v Edge nebo Chromu. Složku doplňku najdeš přes ikonu Atlasu u hodin. Po přechodu na nové vydání doplněk znovu načti a obnov kartu Atlasu.

## Zbraně

Když se tvoje zbraň liší od doporučené, použij přepínač **Moje zbraň** a **Doporučená**. Pro samostatné ilustrace povol stahování obrázků v Nastavení. Dostupné obrázky se ukládají do počítače. Identifikátory vycházejí z [genshin-db](https://github.com/theBowja/genshin-db), obrázky se načítají z Enka.Network nebo HoYoLABu.

Teyvat Atlas je neoficiální fanouškovský projekt pro Genshin Impact.
