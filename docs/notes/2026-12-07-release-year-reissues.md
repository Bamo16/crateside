# Release years and labels that change when a fill is dated by the song's first release

Date: 2026-12-07. For [#185](https://github.com/Bamo16/crateside/issues/185) and the 2026-12-07 amendment to
[ADR 0118](../adr/0118-release-year-label-and-cover-are-filled-from-musicbrainz.md).

Measured read-only on a snapshot of the ledger: all 436 tracks with a `Filled` release fill. Each matched
recording was looked up again on MusicBrainz, the earlier-recordings search the new rule makes was run for it,
and the old and new rules were applied with crateside's own `RecordingMatcher`. The old rule reproduced every
stored year. The new release's label was then looked up as the fill does.

**129 of 436 tracks change: 96 in year (and usually label), 33 in label only.** The other
307 keep their year and label. A label-only change can come from MusicBrainz's data moving since the
fill rather than from the new rule: under the old rule, 92 of the 436 recordings now give a
different earliest release than the one stored (never a different year). Tracks without a video ID are keyed by name.

Year changes come first. In the Bamo column: ok, or the year and label that are right.

| Track | Video ID | Old year, label | New year, label | Bamo: |
|---|---|---|---|---|
| 50 Cent – *In Da Club* | `bykSx6ewuac` | 2015, Universal Music Belgium | 2002, Aftermath Entertainment |  |
| Bananarama – *Cruel Summer* | — | 2026, Sony Music | 1983, London Records |  |
| Beyoncé – *Love on Top* | `n0R5uUEjjCk` | 2016, no label | 2011, Columbia |  |
| Big Tymers – *Still Fly* | `KOCZaxzZE34` | 2020, no label | 2002, Cash Money Records |  |
| Billie Eilish – *bad guy* | `ZD6rXLXZOEI` | 2021, no label | 2019, Darkroom Records |  |
| Black Box – *Everybody Everybody* | `7yzKTqj4xdM` | 2000, Buddha Records | 1990, no label |  |
| Bow Wow Wow – *I Want Candy* | `1DVsKl7hQZg` | 1999, no label | 1982, RCA |  |
| Busta Rhymes – *Gimme Some More* | — | 2020, no label | 1998, Elektra |  |
| Cali Swag District – *Teach Me How to Dougie* | `0LLZ-PIx6Ss` | 2011, Sphinx Music Entertainment | 2010, Capitol Records |  |
| Carl Carlton – *Everlasting Love* | `-L4or-De4TM` | 1996, Hip‐O Records | 1974, Back Beat Records |  |
| Chris Lake, Aluna – *Beggin'* | `6i0HqJ1tRn8` | 2026, UMe | 2023, Astralwerks |  |
| Coolio – *Gangsta's Paradise* | `-5qqrMu_AZc` | 2013, Warner Music France | 2001, Warner Strategic Marketing |  |
| Craig Mack – *Flava in Ya Ear* | `-iP-_zycd-M` | 1995, Ultrasound Records | 1994, Bad Boy Records |  |
| Cypress Hill – *Insane in the Brain* | `EfKkX_p_AtY` | 1994, Columbia | 1993, Columbia |  |
| deadmau5, Chris James – *The Veldt (Radio Edit)* | `q76upEkZfek` | 2013, Rodeo Media | 2012, no label |  |
| DMX – *Party Up* | `GbZYtHHrmG4` | 2003, no label | 1999, Ruff Ryders |  |
| Doechii – *NISSAN ALTIMA* | `rv7f1RqCoFU` | 2025, Capitol Records | 2024, Capitol Records |  |
| Donna Lewis – *I Love You Always Forever* | — | 1999, no label | 1996, Atlantic |  |
| Dr. Dre – *Nuthin' But a "G" Thang* | `i4B5VcoaS9s` | 1993, EastWest Japan | 1992, BMG Direct Marketing, Inc. |  |
| DryftiN – *Overclocked (feat. Kasane Teto)* | `Y8Pd2ZAjFg0` | 2026, no label | 2025, no label |  |
| Eliza Rose, Interplanetary Criminal – *B.O.T.A. (Baddest Of Them All) [Edit]* | `a0nPjZkxCzQ` | 2023, no label | 2022, no label |  |
| Eminem – *The Real Slim Shady* | `r5MR7_INQwg` | 2000, no label | 1999, Interscope Records |  |
| Fatboy Slim – *Weapon Of Choice* | `TsRvbnQVI6I` | 2026, Universal Music | 2001, Skint Records |  |
| Genesis – *Invisible Touch* | `hHdBRygLBxc` | 2009, Rhino Atlantic | 1986, Atlantic |  |
| George Michael – *Faith (Remastered)* | `ORJKRYao4x8` | 1992, Marlboro Music | 1987, Epic |  |
| Gloria Estefan – *Turn the Beat Around* | `bF_OABETNq0` | 2007, Sony BMG Music Entertainment | 1993, Epic Soundtrax |  |
| Gloria Gaynor – *Never Can Say Goodbye (Original Version 1982)* | `vQn4fFd8p-8` | 2008, no label | 1974, MGM Records |  |
| Gwen Stefani – *Hollaback Girl* | `7YQESUr8Cxc` | 2020, no label | 2004, Interscope Records |  |
| Harry Styles – *Watermelon Sugar* | `KPM_BYl-EaQ` | 2022, Columbia | 2019, Columbia |  |
| House Of Pain – *Jump Around* | — | 2016, Rhino | 1992, Tommy Boy Music |  |
| Jamiroquai – *Virtual Insanity* | `GieQq3eWSnE` | 2022, Sony Music | 1996, Versailles |  |
| JAWNY – *Honeypie* | — | 2020, FP | 2019, no label |  |
| Jay-Z – *99 Problems* | `60XTSx29OnM` | 2011, no label | 2003, Roc‐A‐Fella Records |  |
| JAŸ-Z – *Dirt Off Your Shoulder* | `9VqxxQwcFCk` | 2011, no label | 2003, Roc‐A‐Fella Records |  |
| Jeremih – *Down On Me (feat. 50 Cent)* | `_fbbxQKQdIc` | 2011, Universal Music | 2010, Def Jam Recordings |  |
| John Denver – *Take Me Home, Country Roads* | `6N2b14J-5tA` | 2022, Universal | 1971, RCA Victor |  |
| Journey – *Faithfully* | `vCVUW10LmFs` | 1993, Columbia | 1983, CBS |  |
| Katy Perry – *I Kissed A Girl* | `usvTbqTHwyw` | 2022, Capitol Records | 2008, Capitol Records |  |
| Kesha – *TiK ToK* | `RxUZLmN5RsY` | 2014, no label | 2009, Jive |  |
| La Bouche – *Be My Lover* | `NruQh0QDTTM` | 2009, SME Strategic Marketing | 1994, RCA |  |
| Lady Gaga – *Bad Romance* | `QdaG6pDOz5A` | 2012, no label | 2009, Cherrytree Records |  |
| Len – *Steal My Sunshine* | `6sfu5QtTQzU` | 2000, Sony Music | 1999, Work |  |
| Lil Wayne, Static Major – *Lollipop* | `D-GVWI2_XOA` | 2023, Polystar | 2008, Cash Money Records |  |
| Ludacris, Nate Dogg – *Area Codes* | `5-oRthIvMd8` | 2025, uDiscover Music | 2001, Def Jam Recordings |  |
| M.C. Hammer – *U Can't Touch This* | `gDCRrvtY78g` | 2000, no label | 1990, Capitol Records |  |
| Mariah Carey – *Fantasy* | `1Irny35dRJo` | 2026, Columbia | 1995, Columbia |  |
| Michael Jackson – *Beat It* | `kOn-HdEg6AQ` | 2003, no label | 1982, Epic |  |
| Michael Jackson – *Who Is It* | `1dspo0Esmy0` | 2009, Epic | 1991, Epic |  |
| Miley Cyrus – *Party In The U.S.A.* | `R1kOdTm9FBk` | 2024, Hollywood Records | 2009, Hollywood Records |  |
| Muse – *Map of the Problematique* | `Nw5AMCEiZms` | 2007, no label | 2006, Helium-3 |  |
| Muse – *Time is Running Out* | `8eB2d_saQo4` | 2004, no label | 2003, Taste Media |  |
| N.W.A. – *Straight Outta Compton* | `9OJStAZz1bc` | 1996, Priority Records | 1988, Priority Records |  |
| Naughty By Nature – *O.P.P. (Re-Recorded)* | `UITUD4g1qA8` | 1992, Telstar Records | 1991, isba |  |
| Nelly Furtado – *All Good Things (Come To An End)* | `THph5Lx2FOo` | 2008, ARS Entertainment | 2006, Geffen |  |
| Nina Sky – *Move Ya Body* | `Yadj4beoLKU` | 2017, Union Square Music | 2011, Universal Music TV |  |
| Nine Inch Nails – *Into The Void* | `Gz-fYWDRubk` | 2008, no label | 1999, Interscope Records |  |
| OutKast – *Hey Ya!* | `ubk1skSE9OA` | 2016, Sony Music TV | 2003, Arista |  |
| Outkast – *So Fresh, So Clean* | `p0SNRDRSOLI` | 2001, no label | 2000, Arista |  |
| P!NK – *Get the Party Started* | `1bfLou9Y2BU` | 2009, no label | 2001, Arista |  |
| Queen – *Bohemian Rhapsody* | `BSTsnWoslP4` | 2001, DTS Entertainment | 1975, Elektra |  |
| Queen – *Don't Stop Me Now* | `1UjLFMg18cY` | 1993, no label | 1978, Elektra |  |
| Radiohead – *Creep* | `zFYEYRcjK2g` | 2011, Warner Music Korea | 1992, Capitol Records |  |
| Real McCoy – *Run Away* | `6xVs6vU_b7A` | 2016, Warner Music Central Europe | 1994, BMG |  |
| Rick Ross – *Hustlin'* | `ew9o4gRbHWo` | 2023, Polystar | 2006, Def Jam Recordings |  |
| Right Said Fred – *I'm Too Sexy* | `F77legJF3HY` | 1993, no label | 1991, Charisma Records America, Inc. |  |
| Roxette – *It Must Have Been Love* | `lnl9U-hHp1I` | 1997, no label | 1990, Parlophone |  |
| Scatman John – *Scatman (ski-ba-bop-ba-dop-bop)* | `Eht9W25tDZo` | 2009, no label | 1995, Columbia |  |
| Sir Mix-A-Lot – *Baby Got Back* | `-TsEFYY95mE` | 2025, uDiscover Music | 1992, PolyGram |  |
| Skee-Lo – *I Wish* | — | 1996, Warner Music Group Germany | 1995, MCA Music Entertainment S.A. |  |
| Smash Mouth – *Walkin' On The Sun* | `v-4pqHjpguE` | 2002, Columbia | 1997, Interscope Records |  |
| SNAP! – *Rhythm Is a Dancer (7" Edit)* | `P-IHYOpI3gc` | 2021, no label | 1992, Ariola |  |
| Snoop Dogg – *Drop It Like It's Hot* | `ldjajgAHAu4` | 2015, OUAT 2004 | 2007, UMG Recordings, Inc. |  |
| Snoop Dogg – *Gin and Juice* | `1TqQvCdGSPk` | 2003, no label | 1993, Death Row Records |  |
| Steve Perry – *Oh Sherrie* | `krGdPoiCQ8I` | 2013, no label | 1984, CBS |  |
| Sublime – *What I Got* | `0LZzpx0VLPM` | 1997, MCA Records | 1996, MCA Records |  |
| t.A.T.u. – *All The Things She Said* | `ujpvNvSgcic` | 2006, no label | 2001, Interscope Records |  |
| T.I. – *What You Know* | `_Ym7Mg4yTZc` | 2020, no label | 2006, Grand Hustle |  |
| Tag Team – *Whoomp! There It Is (Radio Edit)* | `L6mNa_QZVHg` | 1996, no label | 1993, Bellmark Records |  |
| Technotronic – *Pump Up the Jam* | `y_-SP55sRig` | 2002, BBC Records | 1989, SBK Records |  |
| Technotronic, Ya Kid K – *Move This* | `TsNcyrjhzQo` | 1998, Simitar Entertainment | 1989, SBK Records |  |
| The Coup – *The Guillotine* | — | 2020, Anti‐ | 2012, Anti‐ |  |
| The Doobie Brothers – *What a Fool Believes* | `o1BqHjNafRk` | 2010, Sony Music | 1978, Warner Bros. Records |  |
| The Notorious B.I.G. – *Big Poppa (2005 Remaster)* | `rOHTCzwsg1s` | 2017, Bad Boy Entertainment | 1994, no label |  |
| The Notorious B.I.G. – *Juicy (2005 Remaster)* | `etlx02dJM3g` | 2020, no label | 1994, no label |  |
| The Presidents of The United States of America – *Lump* | `5vEPie4kykw` | 1996, Beat | 1994, Columbia |  |
| The Smashing Pumpkins – *Zero (Remastered 2012)* | `vDgUTnIyDtQ` | 2001, Virgin | 1995, Virgin |  |
| The Sugarhill Gang – *Rapper's Delight* | — | 1989, Jive | 1979, Frog Records |  |
| The Weeknd – *Blinding Lights* | `J7p4bzqLvCw` | 2021, Polystar | 2019, no label |  |
| The Who – *Eminence Front* | `BfrUQA2tb6M` | 2019, UMC | 1982, Polydor |  |
| Timbaland, Keri Hilson, D.O.E. – *The Way I Are* | `iM6iO8TD3tM` | 2020, no label | 2007, Interscope Records |  |
| TLC – *No Scrubs* | `18SwG-kep7s` | 2020, no label | 1999, Som Livre |  |
| WALK THE MOON – *Anna Sun* | `gP0BRG-oN54` | 2012, RCA | 2010, Anna Sun Music |  |
| Will Smith – *Gettin' Jiggy Wit It* | `5VPm2yckO3k` | 1998, Versailles | 1997, Columbia |  |
| Wiz Khalifa – *Black and Yellow* | `O7_hvm34Obo` | 2011, Universal Music | 2010, Atlantic |  |
| Yellowcard – *Ocean Avenue* | `LvyHVgocP_0` | 2021, no label | 2003, Capitol Records |  |
| Yes – *Owner of a Lonely Heart* | `IG_VDj8Eh_g` | 1999, Compass Productions | 1983, wea |  |
| Adele – *Someone Like You* | `UQ8cXH7qbVU` | 2011, no label | 2011, Hostess Entertainment Unlimited |  |
| Aiobahn, Dan Soleil, Min-Seung Kim, Josha van der Horst, Nathan Nicholson – *On Repeat* | `xWAeHGl_p_w` | 2024, avex trax | 2024, bitbird |  |
| Beck – *Dreams* | `VitGoB06nWQ` | 2015, Fonograf Records | 2015, Capital Recordings |  |
| BLACKPINK – *JUMP* | `r6Eei81SuqE` | 2025, YGEX | 2025, YG Entertainment |  |
| Carpenter Brut – *Le perv* | `1bmO_ZnTUrc` | 2012, No Quarter Prod | 2012, Black Bus Records |  |
| Chanpan, Grace Dumdaw, Lance Tran, Matthew Tran, Frankie Scoca – *endlessly* | `D_g4udDanNM` | 2025, no label | 2025, EQT Recordings |  |
| Die Antwoord, Lil Tommy Terror – *Wings On My Penis* | `CE-hC5JK7cU` | 2016, Beat Records | 2016, Zef Recordz |  |
| Ed Sheeran – *Bad Habits* | `hJWSZDJb-W4` | 2021, Asylum Records | 2021, Asylum Records UK |  |
| Glass Animals, Denzel Curry – *Tokyo Drifting* | `ZgfYwoci2dw` | 2019, Polydor | 2019, Wolf Tone Ltd. |  |
| Louis The Child, K.Flay – *It's Strange* | `Q6W6Lm3MgGA` | 2015, Ultra Records | 2015, Next Wave Records |  |
| Mac Miller – *Dang! (feat. Anderson .Paak)* | `Cg90gxYZ1C0` | 2016, no label | 2016, Warner Bros. Records |  |
| Madeon – *Be Fine* | `7yuH-dkSM_A` | 2019, Sony Music Labels Inc. | 2019, Columbia |  |
| Massive Attack, Mos Def – *I Against I (2006 Digital Remaster)* | `6n_de7Ieoh0` | 2002, Virgin | 2002, no label |  |
| Moby – *South Side (feat. Gwen Stefani)* | `GXKg0sNTKXE` | 1999, Mute | 1999, no label |  |
| Nelly, Paul Wall, Ali & Gipp – *Grillz* | `-w3suuxUJLQ` | 2005, Universal Music Group | 2005, Promo Only |  |
| Nia Archives – *18 & Over* | `j-BlhHhzboM` | 2021, HIJINXX | 2021, no label |  |
| OneRepublic – *Counting Stars* | `_GWKkqNoyEA` | 2013, no label | 2013, Interscope Records |  |
| Papa Roach – *Last Resort* | `j2R6uT7uLFg` | 2000, DreamWorks Records | 2000, Geffen |  |
| Pendulum, Wargasm (UK) – *Cannibal* | `gTv5eAPWiaY` | 2025, Mushroom Music | 2025, Virgin Music Group |  |
| Pharrell Williams – *Happy (From "Despicable Me 2")* | `dJqxQzxLbHM` | 2013, no label | 2013, Back Lot Music |  |
| Phil Collins – *Take Me Home (2016 Remaster)* | `rnjAqU1e_4o` | 1985, wea | 1985, Virgin |  |
| Porter Robinson – *Sad Machine* | `6M-F1vV3Dks` | 2014, Astralwerks | 2014, Universal Music Group |  |
| Post Malone & Swae Lee – *Sunflower* | `r7Rn4ryE_w8` | 2018, no label | 2018, Republic Records |  |
| Rob Zombie – *Superbeast* | `QC0BBgOdspo` | 1998, Geffen | 1998, BMG Direct |  |
| Snail's House – *Moonrize* | `dG2x-9yelMo` | 2024, no label | 2024, studiosnail |  |
| Talk Talk – *It's My Life (1997 Remaster)* | `yWQezjGjiqs` | 1984, Parlophone | 1984, EMI |  |
| The Chemical Brothers – *Eve Of Destruction* | `axNaYsxmrJs` | 2019, Virgin EMI Records | 2019, Virgin |  |
| The Chemical Brothers – *The Salmon Dance* | `T7cuw9WVrGI` | 2007, no label | 2007, EMI Music Australia |  |
| The Crystal Method – *Roll It Up* | `K3KakTN4uVA` | 2001, Geffen | 2001, no label |  |
| The Smashing Pumpkins – *1979* | `A6M0yLxLCNA` | 1995, Virgin | 1995, Virgin Records America, Inc. |  |
| The xx – *Intro* | `xMV6l2y67rk` | 2009, Young | 2009, Young Turks |  |
| Toby Fox – *Field of Hopes and Dreams* | `ymNgfwgh1TU` | 2018, Fangamer | 2018, Materia Collective |  |
| TOMORA, AURORA, Tom Rowlands – *Celebration* | `gDd8dnwEQ94` | 2026, no label | 2026, Fontana |  |
