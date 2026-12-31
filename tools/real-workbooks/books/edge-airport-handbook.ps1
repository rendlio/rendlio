# The handbook of an airport in twenty languages: rich text, every underline, every angle, every direction of writing.
param($book, $pictures)

$ink = Rgb 22 50 79
$gold = Rgb 214 158 46
$pale = Rgb 232 240 247
$white = Rgb 255 255 255

# A cell of several pieces, each with its own letters: Rich $cell @(@('text', @{ bold = $true }), ...).
function Rich($cell, [object[]] $pieces) {
    $cell.Value2 = ($pieces | ForEach-Object { $_[0] }) -join ''
    $at = 1
    foreach ($piece in $pieces) {
        if ($piece.Count -gt 1 -and $piece[0].Length) {
            $font = $cell.Characters($at, $piece[0].Length).Font
            foreach ($key in $piece[1].Keys) {
                $name = @{ font = 'Name'; size = 'Size'; bold = 'Bold'; italic = 'Italic'; underline = 'Underline'; color = 'Color'
                    up = 'Superscript'; down = 'Subscript'; strike = 'Strikethrough' }[$key]
                [RealWorkbooks.Com]::Set($font, $name, $piece[1][$key])
            }
        }
        $at += $piece[0].Length
    }
}
$under = @{ single = 2; double = -4119; account = 4; doubleAccount = 5 }

# ---------------------------------------------------------------- 1. Welcome
$sheet = $book.Worksheets.Item(1)
$sheet.Name = 'Welcome'
$book.Application.ActiveWindow.DisplayGridlines = $false
Style $sheet.Cells @{ font = 'Calibri'; size = 10.5 }
Widths $sheet A 2, 10.3, 10.3, 10.3, 10.3, 10.3, 10.3, 10.3, 9

Style $sheet.Range('B2:I3') @{ merge = $true; fill = $ink; color = $white; across = 'Center'; down = 'Center'; wrap = $true; font = 'Cambria'; size = 20; height = 46 }
Rich $sheet.Range('B2') @(
    @('Port Aurelia ', @{ bold = $true }), @('International', @{ italic = $true; color = $gold }), @("`nHandbook for passengers and staff", @{ size = 13; font = 'Verdana' }),
    @('  2027/28', @{ size = 9; up = $true; color = (Rgb 170 200 230) }))
$sheet.Range('B4').Value2 = 'Terminal A  ·  Terminal B  ·  Seaplane pier  ·  Railway station under the hall'
$sheet.Range('B4:I4').HorizontalAlignment = 7
Style $sheet.Range('B4:I4') @{ italic = $true; fill = $gold; height = 19 }

Style $sheet.Range('B6:I6') @{ merge = $true; wrap = $true; across = 'Justify'; down = 'Justify'; height = 80 }
Rich $sheet.Range('B6') @(
    @('Welcome. ', @{ bold = $true; size = 14; color = $ink }), @('This handbook says in twenty languages where to go, what to pay and whom to ask. It is printed twice a year; what has '),
    @('changed since the last edition', @{ underline = $under.single }), @(' is underlined, what is '), @('no longer valid', @{ strike = $true; color = (Rgb 160 0 0) }),
    @(' is struck through, and what '), @('nobody may forget', @{ bold = $true; italic = $true; underline = $under.double }), @(' is underlined twice. The hall is 312 m long and 28'),
    @(' ', @{ }), @('000 m', @{ }), @('2', @{ up = $true }), @(' large; its air is changed four times an hour and holds less than 800 ppm of CO'), @('2', @{ down = $true }),
    @('. Water from every tap is drinkable (H'), @('2', @{ down = $true }), @('O, pH 7'), @('.4', @{ size = 7 }), @(').'))

Put $sheet 'B8' @(@('Where', '', 'Level', 'Walk', 'Charge', '', 'Total', 'Note'), @('Check-in, desks 1–48', '', 0, 4, 0, '', '=F9*2', '1'), @('Passport control', '', 1, 7, 12.5, '', '=F10*2', '2'),
    @('Lounge "Halcyon"', '', 2, 11, 38.75, '', '=F11*2', '1, 3'), @('Seaplane pier', '', -1, 24, 1250, '', '=F12*2', '4'), @('Sum', '', '', '=SUM(E9:E12)', '=SUM(F9:F12)', '', '=SUM(H9:H12)', ''))
Style $sheet.Range('B8:I8') @{ bold = $true; color = $white; fill = $ink; across = 'Center' }
Style $sheet.Range('F9:H13') @{ format = '_-* #,##0.00_-;-* #,##0.00_-;_-* "-"??_-;_-@_-' }
$sheet.Range('F12').Font.Underline = $under.account
$sheet.Range('H12').Font.Underline = $under.account
$sheet.Range('F13').Font.Underline = $under.doubleAccount
$sheet.Range('H13').Font.Underline = $under.doubleAccount
$sheet.Range('B13').Font.Underline = $under.doubleAccount
$sheet.Range('E12').Font.Underline = $under.single
$sheet.Range('E13').Font.Underline = $under.double
$sheet.Range('I9:I12').NumberFormat = '@'
Put $sheet 'I9' @(@('1'), @('2'), @('1, 3'), @('4'))
Style $sheet.Range('I9:I12') @{ size = 8; across = 'Right' }
$sheet.Range('I9:I12').Font.Superscript = $true
Style $sheet.Range('E9:E13') @{ format = '0" min"' }
Border $sheet.Range('B8:I13') 'Bottom', 'Top' 'Medium' $ink
Border $sheet.Range('B9:I12') 'InsideH' 'Hair' $ink

# Text that runs over its neighbours, on the left, on the right, on both, and what stops it.
$sheet.Range('B15').Value2 = 'Text that does not fit its cell'
Style $sheet.Range('B15:I15') @{ bold = $true; size = 12; color = $ink }
Border $sheet.Range('B15:I15') 'Bottom' 'Thin' $gold
$sheet.Range('B16').Value2 = 'From the left edge this line runs over four empty cells to the right.'
$sheet.Range('F17').Value2 = 'From the middle this line runs over both of its neighbours, left and right.'
$sheet.Range('F17').HorizontalAlignment = $AlignOf.Center
$sheet.Range('I18').Value2 = 'From the right edge this line runs to the left over four empty cells.'
$sheet.Range('I18').HorizontalAlignment = $AlignOf.Right
$sheet.Range('E19').Value2 = 'Stopped on both sides by the cells beside it'
$sheet.Range('E19').HorizontalAlignment = $AlignOf.Center
$sheet.Range('D19').Value2 = 'left'
$sheet.Range('F19').Formula = '="right"'
$sheet.Range('B20').Value2 = 'Stopped by a cell that holds an empty text'
$sheet.Range('C20').Formula = '=""'
$sheet.Range('E20').Value2 = 'Indented by three, over the edge'
$sheet.Range('E20').IndentLevel = 3
$sheet.Range('I20').Value2 = 'Indented from the right by two'
Style $sheet.Range('I20') @{ across = 'Right'; indent = 2 }
$sheet.Range('B21').Value2 = '. '
Style $sheet.Range('B21:E21') @{ across = 'Fill' }
$sheet.Range('F21').Value2 = '<>'
$sheet.Range('F21').HorizontalAlignment = $AlignOf.Fill
$sheet.Range('G21').Value2 = -123.5
$sheet.Range('G21').HorizontalAlignment = $AlignOf.Fill
$sheet.Range('H21').Value2 = 'Longer than its cell and filled'
$sheet.Range('H21').HorizontalAlignment = $AlignOf.Fill
$sheet.Range('I21').Value2 = 'end'
$sheet.Range('B22').Value2 = 'This one is shrunk until it fits into two'
$sheet.Range('B22:C22').Merge()
$sheet.Range('B22').ShrinkToFit = $true
$sheet.Range('D22').Value2 = 'Shrunk to almost nothing because the cell is far too small for all that is said in it'
$sheet.Range('D22').ShrinkToFit = $true
$sheet.Range('E22').Value2 = 1234567890.123
Style $sheet.Range('E22') @{ format = '#,##0.000' }
$sheet.Range('E22').ShrinkToFit = $true
Rich $sheet.Range('F22') @(@('Rich ', @{ bold = $true; size = 14 }), @('and shrunk ', @{ color = (Rgb 160 0 0) }), @('together', @{ italic = $true; size = 8 }))
$sheet.Range('F22').ShrinkToFit = $true
$sheet.Range('G22:I22').Merge()
$sheet.Range('G22').Value2 = "First line`nsecond line without wrapping"
$sheet.Range('G22').WrapText = $false

$long = 'Donaudampfschifffahrtselektrizitätenhauptbetriebswerkbauunterbeamtengesellschaft'
Style $sheet.Range('B23:C23') @{ merge = $true; wrap = $true; height = 60; size = 9 }
$sheet.Range('B23').Value2 = $long
Style $sheet.Range('D23') @{ wrap = $true; size = 8; across = 'Center'; down = 'Center' }
$sheet.Range('D23').Value2 = "tab`there, soft$([char]0xAD)hyphens$([char]0xAD)in$([char]0xAD)between, no$([char]0xA0)break$([char]0xA0)here"
Style $sheet.Range('E23:F23') @{ merge = $true; wrap = $true; size = 9; across = 'Right'; down = 'Bottom' }
$sheet.Range('E23').Value2 = "one`n`n  three, after two spaces  `nfour"
Style $sheet.Range('G23:H23') @{ merge = $true; wrap = $true; size = 9; down = 'Top' }
$sheet.Range('G23:H23').HorizontalAlignment = -4117
$sheet.Range('G23').Value2 = 'Distributed over the width and the height of its cell'
$sheet.Range('G23:H23').VerticalAlignment = -4117
Style $sheet.Range('I23') @{ wrap = $true; size = 8 }
$sheet.Range('I23').Value2 = 'https://aurelia.example/gates/B22?lang=rm&print=1'
Border $sheet.Range('B16:I23') 'Grid' 'Hair' (Rgb 150 165 180)

# Underlines, one row, on cells that are wide, narrow, wrapped and merged.
Put $sheet 'B25' @(, @('Single', 'Double', 'Account', 'Two account', 1234.5, -0.004, 'gjpqy', "two`nlines"))
Style $sheet.Range('B25:I25') @{ height = 34; down = 'Center' }
$kinds = $under.single, $under.double, $under.account, $under.doubleAccount, $under.account, $under.doubleAccount, $under.single, $under.double
for ($at = 0; $at -lt 8; $at++) { $sheet.Cells.Item(25, 2 + $at).Font.Underline = $kinds[$at] }
Style $sheet.Range('F25:G25') @{ format = '#,##0.00_);[Red](#,##0.00)' }
$sheet.Range('I25').WrapText = $true
Style $sheet.Range('D25:E25') @{ across = 'Center' }
$sheet.Range('H25').Font.Strikethrough = $true
$sheet.Range('H25').Font.Size = 16
Border $sheet.Range('B25:I25') 'Grid' 'Thin' (Rgb 150 165 180)

# Raised and lowered letters beside each other, of many sizes.
Style $sheet.Range('B27:I27') @{ merge = $true; height = 40; down = 'Center'; across = 'Center' }
Rich $sheet.Range('B27') @(
    @('x', @{ italic = $true; font = 'Cambria'; size = 20 }), @('i', @{ down = $true; font = 'Cambria'; size = 20 }), @('2n', @{ up = $true; font = 'Cambria'; size = 20 }), @('  ≤  ', @{ size = 14 }),
    @('1st', @{ size = 14 }), @(' 1', @{ size = 14 }), @('st', @{ up = $true; size = 14 }), @(' No', @{ size = 14 }), @('o', @{ up = $true; underline = $under.single; size = 14 }),
    @('  Fe'), @('2', @{ down = $true }), @('(SO'), @('4', @{ down = $true }), @(')'), @('3', @{ down = $true }), @('  10'), @('−12', @{ up = $true; bold = $true; color = (Rgb 160 0 0) }), @(' m'), @('·s'), @('−2', @{ up = $true }))
Style $sheet.Range('B29:I33') @{ merge = $true; wrap = $true; down = 'Top'; font = 'Georgia'; size = 10; fill = $pale }
Rich $sheet.Range('B29') @(
    @("House rules`n", @{ font = 'Georgia'; bold = $true; size = 13; color = $ink }), @("1.`tNo smoking, not even at the pier.`n2.`t"), @('Dogs', @{ bold = $true }), @(" on a lead; "),
    @('CATS IN A BOX', @{ font = 'Courier New'; size = 9 }), @(".`n3.`tLost something? Room "), @('B‑017', @{ font = 'Arial'; bold = $true; color = $gold }), @(", open 6–22 h.`n4.`tWhoever finds a mistake in this handbook writes to "),
    @('handbook@aurelia.example', @{ underline = $under.single; color = (Rgb 5 99 193) }), @(' and gets the next edition free of charge.'))
Border $sheet.Range('B29:I33') 'Left' 'Thick' $gold

Page $sheet @{ margins = 1.5, 1.6, 1.2, 1.5, 0.7, 0.7; area = 'A1:I34'; centered = $true
    LeftHeader = '&"Cambria,Bold"&12&K16324FPort Aurelia'; RightHeader = '&"Calibri,Italic"&9&A'; CenterFooter = '&"Georgia,Regular"&8– &P of &N –'; RightFooter = '&8H&YS2&Y edition 7&X th&X' }

# ---------------------------------------------------------------- 2. Phrases
$words = New-Sheet $book 'Phrases'
Style $words.Cells @{ font = 'Calibri'; size = 9 }
$tongues = @('English', 'Deutsch', 'Français', 'Rumantsch', 'Română', 'Ελληνικά', 'Русский', 'Türkçe', 'Tiếng Việt', 'العربية', 'עברית', 'فارسی', 'हिन्दी', 'ไทย', '中文', '日本語', '한국어')
$tags = 'en', 'de', 'fr', 'rm', 'ro', 'el', 'ru', 'tr', 'vi', 'ar', 'he', 'fa', 'hi', 'th', 'zh', 'ja', 'ko'
$phrases = @(
    @('First words', 'Welcome', 'Willkommen', 'Bienvenue', 'Bainvegni', 'Bun venit', 'Καλώς ήρθατε', 'Добро пожаловать', 'Hoş geldiniz', 'Chào mừng', 'أهلاً وسهلاً', 'ברוכים הבאים', 'خوش آمدید', 'स्वागत है', 'ยินดีต้อนรับ', '欢迎光临', 'ようこそ', '환영합니다'),
    @('', 'Good morning', 'Guten Morgen', 'Bonjour', 'Bun di', 'Bună dimineața', 'Καλημέρα', 'Доброе утро', 'Günaydın', 'Chào buổi sáng', 'صباح الخير', 'בוקר טוב', 'صبح بخیر', 'सुप्रभात', 'สวัสดีตอนเช้า', '早上好', 'おはようございます', '좋은 아침입니다'),
    @('', 'Thank you very much', 'Vielen Dank', 'Merci beaucoup', 'Grazia fitg', 'Mulțumesc mult', 'Ευχαριστώ πολύ', 'Большое спасибо', 'Çok teşekkür ederim', 'Cảm ơn rất nhiều', 'شكراً جزيلاً', 'תודה רבה', 'خیلی ممنون', 'बहुत धन्यवाद', 'ขอบคุณมาก', '非常感谢', 'どうもありがとうございます', '대단히 감사합니다'),
    @('', 'Excuse me, do you speak English?', 'Entschuldigung, sprechen Sie Englisch?', 'Excusez-moi, parlez-vous anglais ?', 'Stgisai, discurris Vus englais?', 'Scuzați-mă, vorbiți engleza?', 'Συγγνώμη, μιλάτε αγγλικά;', 'Извините, вы говорите по-английски?', 'Affedersiniz, İngilizce biliyor musunuz?', 'Xin lỗi, bạn có nói tiếng Anh không?', 'عفواً، هل تتكلم الإنجليزية؟', 'סליחה, אתה מדבר אנגלית?', 'ببخشید، انگلیسی صحبت می‌کنید؟', 'क्षमा कीजिए, क्या आप अंग्रेज़ी बोलते हैं?', 'ขอโทษครับ คุณพูดภาษาอังกฤษได้ไหม', '对不起，您会说英语吗？', 'すみません、英語を話せますか。', '실례합니다, 영어를 하십니까?'),
    @('The way', 'Where is gate B22?', 'Wo ist Flugsteig B22?', 'Où est la porte B22 ?', 'Nua è la porta B22?', 'Unde este poarta B22?', 'Πού είναι η πύλη B22;', 'Где выход B22?', 'B22 kapısı nerede?', 'Cửa B22 ở đâu?', 'أين البوابة B22؟', 'איפה שער B22?', 'گیت B22 کجاست؟', 'गेट B22 कहाँ है?', 'ประตู B22 อยู่ที่ไหน', 'B22登机口在哪里？', 'B22番ゲートはどこですか。', 'B22번 탑승구가 어디입니까?'),
    @('', 'Straight on, then left', 'Geradeaus, dann links', 'Tout droit, puis à gauche', 'Adina dretg, lura a sanestra', 'Drept înainte, apoi la stânga', 'Ευθεία και μετά αριστερά', 'Прямо, потом налево', 'Düz gidin, sonra sola', 'Đi thẳng, rồi rẽ trái', 'إلى الأمام ثم إلى اليسار', 'ישר ואז שמאלה', 'مستقیم، بعد به چپ', 'सीधे, फिर बाएँ', 'ตรงไป แล้วเลี้ยวซ้าย', '直走，然后左转', 'まっすぐ行って左です', '직진하다가 왼쪽입니다'),
    @('', 'Exit', 'Ausgang', 'Sortie', 'Sortida', 'Ieșire', 'Έξοδος', 'Выход', 'Çıkış', 'Lối ra', 'خروج', 'יציאה', 'خروج', 'निकास', 'ทางออก', '出口', '出口', '출구'),
    @('', 'The train leaves at 14:35 from platform 3', 'Der Zug fährt um 14:35 von Gleis 3', 'Le train part à 14 h 35 de la voie 3', 'Il tren parta las 14:35 dal binari 3', 'Trenul pleacă la 14:35 de la linia 3', 'Το τρένο φεύγει στις 14:35 από την αποβάθρα 3', 'Поезд отправляется в 14:35 с пути 3', 'Tren 14:35''te 3. perondan kalkıyor', 'Tàu khởi hành lúc 14:35 từ ke số 3', 'يغادر القطار في 14:35 من الرصيف 3', 'הרכבת יוצאת ב-14:35 מרציף 3', 'قطار ساعت 14:35 از سکوی 3 حرکت می‌کند', 'ट्रेन 14:35 बजे प्लेटफ़ॉर्म 3 से चलती है', 'รถไฟออกเวลา 14:35 น. จากชานชาลา 3', '火车14:35从3号站台发车', '列車は14時35分に3番線から出ます', '기차는 14:35에 3번 승강장에서 출발합니다'),
    @('Danger', 'Do not leave your luggage alone', 'Lassen Sie Ihr Gepäck nicht unbeaufsichtigt', 'Ne laissez pas vos bagages sans surveillance', 'Na laschai betg Vossa bagascha senza survegliar', 'Nu lăsați bagajele nesupravegheate', 'Μην αφήνετε τις αποσκευές σας', 'Не оставляйте багаж без присмотра', 'Bagajınızı gözetimsiz bırakmayın', 'Đừng để hành lý không người trông', 'لا تترك أمتعتك دون مراقبة', 'אל תשאירו מטען ללא השגחה', 'چمدان خود را تنها نگذارید', 'अपना सामान अकेला न छोड़ें', 'อย่าทิ้งกระเป๋าไว้โดยไม่มีคนดูแล', '请勿将行李置于无人看管处', '荷物から離れないでください', '짐을 두고 자리를 비우지 마십시오'),
    @('', 'Fire! Leave the building', 'Feuer! Verlassen Sie das Gebäude', 'Au feu ! Quittez le bâtiment', 'Fieu! Bandunai l''edifizi', 'Foc! Părăsiți clădirea', 'Φωτιά! Βγείτε από το κτίριο', 'Пожар! Покиньте здание', 'Yangın! Binayı terk edin', 'Cháy! Hãy rời khỏi tòa nhà', 'حريق! غادروا المبنى', 'אש! צאו מהבניין', 'آتش! ساختمان را ترک کنید', 'आग! इमारत से बाहर निकलें', 'ไฟไหม้! ออกจากอาคาร', '着火了！请离开大楼', '火事です！建物から出てください', '불이야! 건물에서 나가십시오'),
    @('', 'Doctor', 'Arzt', 'Médecin', 'Medi', 'Medic', 'Γιατρός', 'Врач', 'Doktor', 'Bác sĩ', 'طبيب', 'רופא', 'پزشک', 'डॉक्टर', 'แพทย์', '医生', '医者', '의사'),
    @('', 'I am allergic to nuts', 'Ich bin allergisch gegen Nüsse', 'Je suis allergique aux noix', 'Jau sun allergic a nuschs', 'Sunt alergic la nuci', 'Είμαι αλλεργικός στους ξηρούς καρπούς', 'У меня аллергия на орехи', 'Fındığa alerjim var', 'Tôi dị ứng với các loại hạt', 'لدي حساسية من المكسرات', 'אני אלרגי לאגוזים', 'به آجیل حساسیت دارم', 'मुझे मेवों से एलर्जी है', 'ฉันแพ้ถั่ว', '我对坚果过敏', 'ナッツアレルギーがあります', '견과류 알레르기가 있습니다'),
    @('Money', 'How much is it?', 'Wie viel kostet das?', 'Combien ça coûte ?', 'Quant custa quai?', 'Cât costă?', 'Πόσο κάνει;', 'Сколько это стоит?', 'Ne kadar?', 'Bao nhiêu tiền?', 'كم السعر؟', 'כמה זה עולה?', 'قیمت چند است؟', 'यह कितने का है?', 'ราคาเท่าไร', '多少钱？', 'いくらですか。', '얼마입니까?'),
    @('', 'The receipt, please', 'Die Quittung, bitte', 'Le reçu, s''il vous plaît', 'La quittanza, per plaschair', 'Chitanța, vă rog', 'Την απόδειξη, παρακαλώ', 'Чек, пожалуйста', 'Fiş, lütfen', 'Cho tôi xin hóa đơn', 'الإيصال من فضلك', 'קבלה, בבקשה', 'رسید، لطفاً', 'कृपया रसीद दीजिए', 'ขอใบเสร็จด้วย', '请给我收据', '領収書をお願いします', '영수증 주세요'),
    @('', 'Have a good journey', 'Gute Reise', 'Bon voyage', 'Bun viadi', 'Călătorie plăcută', 'Καλό ταξίδι', 'Счастливого пути', 'İyi yolculuklar', 'Chúc thượng lộ bình an', 'رحلة سعيدة', 'נסיעה טובה', 'سفر بخیر', 'शुभ यात्रा', 'เดินทางโดยสวัสดิภาพ', '一路平安', 'よいご旅行を', '즐거운 여행 되십시오'))
Put $words 'A1' @(, @('Fifteen phrases in seventeen languages'))
Style $words.Range('A1:H1') @{ size = 16; bold = $true; color = $ink; height = 28 }
Put $words 'A2' @(, (@('', 'No') + $tongues))
Put $words 'A3' @(, (@('', '') + $tags))
$rows = @()
for ($at = 0; $at -lt $phrases.Count; $at++) { $rows += , (@($phrases[$at][0], ($at + 1)) + $phrases[$at][1..17]) }
Put $words 'A4' $rows
Widths $words A (@(5, 4) + @(17) * 17)
Style $words.Range('A2:S2') @{ bold = $true; color = $white; fill = $ink; height = 62; down = 'Bottom'; size = 11 }
$words.Range('C2:S2').Orientation = 45
Style $words.Range('A3:S3') @{ italic = $true; fill = $gold; across = 'Center'; size = 8 }
Border $words.Range('C2:S2') 'InsideV', 'Left', 'Right' 'Thin' $white
Style $words.Range('B4:S18') @{ wrap = $true; down = 'Center' }
Style $words.Range('B4:B18') @{ across = 'Center'; size = 13; bold = $true; color = $gold; format = '[DBNum1][$-804]General' }
Border $words.Range('A4:S18') 'Grid' 'Thin' (Rgb 170 185 200)
foreach ($block in 'A4:A7', 'A8:A11', 'A12:A15', 'A16:A18') {
    Style $words.Range($block) @{ merge = $true; turn = 90; bold = $true; across = 'Center'; down = 'Center'; size = 12; fill = $pale; color = $ink }
    Border $words.Range(($block -replace 'A(\d+)$', 'S$1')) 'Bottom' 'Medium' $ink
}
foreach ($column in 'L', 'M', 'N') { Style $words.Range("$($column)4:$($column)18") @{ size = 11 } }
$words.Range('L4:N18').ReadingOrder = -5004
Style $words.Range('O4:O18') @{ font = 'Nirmala UI' }
Style $words.Range('P4:P18') @{ font = 'Leelawadee UI' }
Style $words.Range('Q4:Q18') @{ font = 'Microsoft YaHei' }
Style $words.Range('R4:R18') @{ font = 'Yu Gothic' }
Style $words.Range('S4:S18') @{ font = 'Malgun Gothic' }
$words.Range('4:18').RowHeight = 58
[void] [RealWorkbooks.Com]::Call($words.HPageBreaks, 'Add', $words.Range('A12'))
Page $words @{ landscape = $true; margins = 1, 1.6, 1, 1.4, 0.7, 0.6; rows = '$1:$3'; columns = '$A:$B'; CenterHeader = '&"Calibri,Bold"Phrases / Phrasen / عبارات / 会話'; RightFooter = '&P'; LeftFooter = '&A' }
$words.PageSetup.Zoom = 82

# ---------------------------------------------------------------- 3. Signs
$signs = New-Sheet $book 'Signs'
Style $signs.Cells @{ font = 'Arial'; size = 9 }
Widths $signs A (@(1.5) + @(8.6) * 13)
Put $signs 'B1' @(, @('Signs, and how they hang'))
Style $signs.Range('B1') @{ size = 16; bold = $true; color = $ink; height = 26 }
$angles = -90, -75, -60, -45, -30, -15, 0, 15, 30, 45, 60, 75, 90
$names = 'Gate A1', 'Lost & found', 'Pier 7', 'Customs', 'Taxi', 'Exit', 'Lifts', 'Toilets', 'Police', 'First aid', 'Trains', 'Bureau', 'Chapel'
Put $signs 'B3' @(, @($angles | ForEach-Object { $_ }))
Style $signs.Range('B3:N3') @{ format = '0"°";-0"°"'; across = 'Center'; size = 8; color = (Rgb 100 100 100) }
$row = 4
foreach ($way in @('Left', 'Top'), @('Center', 'Center'), @('Right', 'Bottom')) {
    Put $signs "B$row" @(, $names)
    $line = $signs.Range("B$($row):N$row")
    Style $line @{ height = 66; across = $way[0]; down = $way[1] }
    for ($at = 0; $at -lt 13; $at++) { $signs.Cells.Item($row, 2 + $at).Orientation = $angles[$at] }
    $row++
}
Border $signs.Range('B4:N6') 'Grid' 'Thin' $ink
$signs.Range('B6:N6').Interior.Color = $pale
# Turned heads over a table of numbers, with fills, borders and two lines of text.
Put $signs 'B8' @(@('Monday', "Tuesday`nearly", 'Wednesday', "Thursday`nlate", 'Friday', 'Saturday', 'Sunday and holidays', 'All', 'Share'), @(412, 388, 401, 395, 520, 611, 587, '=SUM(B9:H9)', '=J9/I$9'))
Style $signs.Range('B8:J8') @{ height = 74; bold = $true; wrap = $true; across = 'Center'; down = 'Bottom'; color = $white }
for ($at = 0; $at -lt 9; $at++) {
    $cell = $signs.Cells.Item(8, 2 + $at)
    $cell.Interior.Color = $at % 2 ? $ink : (Rgb 60 110 150)
    $cell.Orientation = $at -lt 5 ? 60 : -52
}
$signs.Range('J9').Formula = '=I9/2904'
Style $signs.Range('J9') @{ format = '0.0%' }
Border $signs.Range('B8:J8') 'Left', 'InsideV', 'Right' 'Medium' $gold
Border $signs.Range('B9:J9') 'Grid' 'Thin' $ink
# Stacked letters: Latin, Chinese, two lines, with a number, in a merged cell, shrunk.
Style $signs.Range('B11:B15') @{ merge = $true }
Style $signs.Range('C11:C15') @{ merge = $true }
Style $signs.Range('D11:E15') @{ merge = $true; wrap = $true }
Style $signs.Range('F11:F15') @{ merge = $true }
Style $signs.Range('G11:G15') @{ merge = $true; across = 'Right'; down = 'Bottom' }
$signs.Range('B11').Value2 = 'AIRPORT'
$signs.Range('C11').Value2 = '出発ロビー'
$signs.Range('D11').Value2 = "TAXI`nBUS`nTRAM"
$signs.Range('F11').Value2 = 90210
$signs.Range('G11').Value2 = 'Ends below the edge of its cell'
$signs.Range('B11:G15').Orientation = -4166
Style $signs.Range('B11:F15') @{ across = 'Center'; down = 'Center'; bold = $true; size = 11; fill = $gold }
Style $signs.Range('C11:C15') @{ font = 'Yu Gothic'; size = 14 }
Style $signs.Range('H11:H15') @{ merge = $true; turn = 90; wrap = $true; across = 'Center'; down = 'Center' }
$signs.Range('H11').Value2 = 'Turned to the left, wrapped, over four lines or perhaps five of them'
Style $signs.Range('I11:I15') @{ merge = $true; turn = -90; across = 'Center'; down = 'Top' }
Rich $signs.Range('I11') @(@('Rich ', @{ bold = $true; size = 14 }), @('and turned', @{ italic = $true; color = (Rgb 160 0 0); underline = $under.single }), @(' CO'), @('2', @{ down = $true }))
Style $signs.Range('J11:L15') @{ merge = $true; turn = 23; wrap = $true; across = 'Center'; down = 'Center' }
$signs.Range('J11').Value2 = 'Twenty-three degrees, in a merged cell of three columns and five rows, wrapped where it has to be'
Style $signs.Range('M11:N12') @{ merge = $true; turn = -8; across = 'Left'; down = 'Center' }
$signs.Range('M11').Value2 = 'مخرج الطوارئ'
$signs.Range('M13:N15').Merge()
Style $signs.Range('M13:N15') @{ turn = 45; across = 'Center'; down = 'Center'; size = 14; bold = $true }
$signs.Range('M13').Value2 = 'ทางออก'
$signs.Range('11:15').RowHeight = 28
Border $signs.Range('B11:N15') 'Grid' 'Thin' $ink
# Turned text that is too long for its cell and has empty or full neighbours.
Put $signs 'C17' @(, @('This runs out of its cell to the upper right', '', '', 'and this one is stopped', 'full', '', 'downwards and far beyond the cell', '', '', 'over the edge'))
Style $signs.Range('B17:N17') @{ height = 60 }
$signs.Range('C17').Orientation = 30
$signs.Range('F17').Orientation = 30
$signs.Range('I17').Orientation = -30
$signs.Range('L17').Orientation = 90
Border $signs.Range('B17:N17') 'Left', 'Right', 'Top', 'Bottom', 'InsideV' 'Hair' $ink
Page $signs @{ landscape = $true; margins = 1.2, 1.4, 1.2, 1.2, 0.6, 0.6; fit = 1, 1; centered = $true; LeftFooter = '&8&A'; RightFooter = '&8&P' }

# ---------------------------------------------------------------- 4. A sheet that is read from the right
$right = New-Sheet $book 'العربية'
[void] $right.Activate()
$right.DisplayRightToLeft = $true
Style $right.Cells @{ font = 'Arial'; size = 11 }
Widths $right A 4, 20, 8, 12, 13, 20
$right.Range('A1').Value2 = 'دليل المسافر – مطار أوريليا الدولي'
Style $right.Range('A1:F2') @{ merge = $true; size = 20; bold = $true; across = 'Center'; down = 'Center'; fill = $ink; color = $white; height = 22 }
Put $right 'A4' @(@('#', 'الخدمة', 'الطابق', 'السعر', 'التاريخ', 'ملاحظات'),
    @(1, 'تسجيل الوصول', 0, 0, [DateTime]::new(2027, 3, 1), 'مفتوح من 05:00 إلى 23:30'),
    @(2, 'صالة "Halcyon" للضيوف', 2, 38.75, [DateTime]::new(2027, 3, 15), 'اتصل بالرقم +00 555 0199 (24/7)'),
    @(3, 'מודיעין ושירות לקוחות', 1, 12.5, [DateTime]::new(2027, 4, 2), 'שלום Hello שלום 123 abc'),
    @(4, 'Lost & found', -1, 1250, [DateTime]::new(2027, 12, 31), 'Room B-017 (الغرفة) next to the lifts'),
    @(5, 'الطوارئ', '', '=SUM(D5:D8)', '', '٠١٢٣٤٥٦٧٨٩ و 0123456789'))
Style $right.Range('A4:F4') @{ bold = $true; fill = $gold; across = 'Center' }
Style $right.Range('D5:D9') @{ format = '#,##0.00 [$ر.س.-401]' }
Style $right.Range('E5:E8') @{ format = '[$-401]d mmmm yyyy'; size = 9 }
Style $right.Range('C5:C9') @{ format = '[$-2000401]0' }
Style $right.Range('F5:F9') @{ wrap = $true }
$right.Range('5:9').RowHeight = 32
Style $right.Range('A5:F9') @{ down = 'Center' }
Border $right.Range('A4:F9') 'Grid' 'Thin' $ink
Border $right.Range('A4:A9') 'Left' 'Thick' $gold
Border $right.Range('A4:F9') 'Bottom' 'Medium' $ink
$right.Range('B11').Value2 = 'هذا السطر طويل ويمتد فوق الخلايا الفارغة إلى اليسار حتى النهاية'
$right.Range('E12').Value2 = 'From the left edge of a sheet that is read from the right'
$right.Range('E12').HorizontalAlignment = $AlignOf.Left
$right.Range('C13').Value2 = 'في الوسط: نص طويل على الجانبين 2027'
$right.Range('C13').HorizontalAlignment = $AlignOf.Center
$right.Range('B14').Value2 = 'مسافة بادئة'
$right.Range('B14').IndentLevel = 3
$right.Range('C14').Value2 = 'أيمن'
$right.Range('C14').HorizontalAlignment = $AlignOf.Right
$right.Range('D14').Value2 = 'يسار'
$right.Range('D14').HorizontalAlignment = $AlignOf.Left
$right.Range('E14').Value2 = 'C++ (مرحبا)!'
$right.Range('E14').ReadingOrder = -5003
$right.Range('F14').Value2 = 'C++ (مرحبا)!'
$right.Range('F14').ReadingOrder = -5004
Border $right.Range('B11:F14') 'Grid' 'Hair' $ink
Style $right.Range('B16:D19') @{ merge = $true; wrap = $true; fill = $pale; down = 'Top' }
Rich $right.Range('B16') @(@('تنبيه: ', @{ bold = $true; size = 14; color = (Rgb 160 0 0) }), @('لا تترك أمتعتك دون مراقبة. '), @('Unattended luggage', @{ font = 'Georgia'; italic = $true }), @(' سيتم نقلها إلى الغرفة '), @('B-017', @{ bold = $true; underline = $under.single }), @(' بعد 15 دقيقة.'))
Style $right.Range('E16:E19') @{ merge = $true; turn = 90; across = 'Center'; down = 'Center'; bold = $true }
$right.Range('E16').Value2 = 'بوابة ٢٢'
Style $right.Range('F16:F19') @{ merge = $true; wrap = $true; across = 'Justify'; down = 'Top'; size = 10 }
$right.Range('F16').Value2 = 'المطار مفتوح طوال أيام السنة، والقطار يغادر كل خمس عشرة دقيقة من المحطة تحت القاعة الكبرى، والماء صالح للشرب.'
$right.Range('16:19').RowHeight = 26
$arrow = $right.Shapes.AddShape(33, $right.Range('B21').Left, $right.Range('B21').Top, 120, 34)
$arrow.TextFrame2.TextRange.Text = 'مخرج'
$arrow.Fill.ForeColor.RGB = $gold
Page $right @{ margins = 1.5, 1.8, 1.5, 1.5, 0.7, 0.7; area = 'A1:F23'; rows = '$4:$4'; CenterHeader = '&"Arial,Bold"مطار أوريليا – &A'; LeftFooter = '&Pمن &N'; gridlines = $true }
$right.PageSetup.PrintHeadings = $true

# ---------------------------------------------------------------- 5. Reading aids and strange letters
$east = New-Sheet $book '読み方'
Style $east.Cells @{ font = 'Yu Gothic'; size = 14 }
Widths $east A 3, 18, 18, 18, 18, 14
$east.Range('B1').Value2 = '空港の案内 ― 読み方と記号'
Style $east.Range('B1:F1') @{ merge = $true; size = 20; bold = $true; height = 40; down = 'Center'; across = 'Center' }
# The readings above these come from raw/edge-airport-handbook.py: this Excel does not let its object model write them.
Put $east 'B3' @(, @('東京', '大阪', '出発', '到着'))
$east.Range('B4').Value2 = '案内所は一階です'
Style $east.Range('B4:C4') @{ merge = $true }
$east.Range('D4').Value2 = '隠された読み'
$east.Range('E4').Value2 = '全角１２３ＡＢＣ半角ｱｲｳ'
$east.Range('E4').Font.Size = 9
Style $east.Range('B3:F4') @{ height = 42; down = 'Bottom' }
Border $east.Range('B3:F4') 'Grid' 'Thin' $ink
Style $east.Range('B6:B10') @{ merge = $true; across = 'Center'; down = 'Center'; size = 18 }
$east.Range('B6').Value2 = '搭乗口「二十二番」、ー（上）'
$east.Range('B6:B10').Orientation = -4166
Style $east.Range('C6:D10') @{ merge = $true; wrap = $true; size = 11; down = 'Top' }
$east.Range('C6').Value2 = '禁則処理：行の先頭に句読点は置かれません。「括弧」や、小さい「っ」「ゃ」も同じです。English words wrap 長い文章の途中で、番号１２３も。'
Style $east.Range('E6:F10') @{ merge = $true; wrap = $true; size = 11; down = 'Center' }
$east.Range('E6:F10').HorizontalAlignment = -4117
$east.Range('E6').Value2 = '均等割り付けの文章は幅いっぱいに広がります。'
$east.Range('6:10').RowHeight = 34
Border $east.Range('B6:F10') 'Grid' 'Thin' $ink
$pair = [char]::ConvertFromUtf32(0x1F1E8) + [char]::ConvertFromUtf32(0x1F1ED)
$family = [char]::ConvertFromUtf32(0x1F468) + [char]0x200D + [char]::ConvertFromUtf32(0x1F469) + [char]0x200D + [char]::ConvertFromUtf32(0x1F467)
Put $east 'B12' @(
    @('Pictographs', ([char]::ConvertFromUtf32(0x2708) + ' ' + [char]::ConvertFromUtf32(0x1F6C4) + ' ' + [char]::ConvertFromUtf32(0x1F6BB)), $pair, $family, ([char]::ConvertFromUtf32(0x1F44D) + [char]::ConvertFromUtf32(0x1F3FD))),
    @('Combined marks', "e$([char]0x301) n$([char]0x303) a$([char]0x30A)", "Z$([char]0x351)$([char]0x32B)a$([char]0x343)$([char]0x32A)l$([char]0x342)$([char]0x320)g$([char]0x34C)$([char]0x327)o$([char]0x310)$([char]0x31F)", "q$([char]0x307)$([char]0x323)", "o$([char]0x308)$([char]0x304)"),
    @('Letters with marks', 'ầ ẫ ộ ữ ỵ', 'ǖ ǘ ǚ ǜ', 'בְּרֵאשִׁית', 'الْعَرَبِيَّةُ'),
    @('Joined letters', 'ffi ffl fi fl ff', 'क्ष्मी त्र ज्ञ', 'நன்றி தமிழ்', 'বাংলা ক্ষ'),
    @('Signs', '€ £ ¥ ₹ ₺ ₪ ฿', '← ↑ → ↓ ⇄ ✓ ✗', '½ ⅓ ¾ № ℡ ™ ©', '℃ ㎡ ㌔ ① ⑳'),
    @('Spaces', "a$([char]0x2003)b$([char]0x2009)c$([char]0x202F)d", "zero$([char]0x200B)width", "   three before", "three after   "),
    @('Beyond the plane', ([char]::ConvertFromUtf32(0x20BB7) + '野家 ' + [char]::ConvertFromUtf32(0x2A6A5)), ([char]::ConvertFromUtf32(0x1D400) + [char]::ConvertFromUtf32(0x1D4D0) + [char]::ConvertFromUtf32(0x1D538)), ([string][char]0xE000), 'end'))
Style $east.Range('B12:F18') @{ size = 12; height = 27; down = 'Center'; font = 'Segoe UI' }
Style $east.Range('B12:B18') @{ size = 9; italic = $true; color = $ink }
Style $east.Range('F13:F14') @{ across = 'Right' }
Border $east.Range('B12:F18') 'Grid' 'Hair' $ink
Page $east @{ margins = 1.5, 1.8, 1.5, 1.5, 0.7, 0.7; area = 'A1:F18'; fit = 1, 0; CenterHeader = '&"Yu Gothic,Bold"&14読み方'; CenterFooter = '&P / &N' }
$east.PageSetup.PaperSize = 9
