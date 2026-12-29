"""The list of number formats for one sitting with Excel (FS-02), and what is stored of its answers.

    python fs02_number_formats.py write  DIR [GROUP ...]
                                                one workbook per code, and the locale and width workbooks;
                                                with groups of the list, the codes of those groups alone
    python fs02_number_formats.py chunks DIR    the codes Excel loaded, 150 to a workbook
    python fs02_number_formats.py store  DIR    the answers, into spec/excel-strings/number-formats.tsv,
                                                spec/excel-strings/narrow-columns.tsv
                                                and src/Rendlio.NumberFormats/excel-locale-names.tsv

fs02-number-formats.ps1 drives Excel between the verbs. Nothing here says what Excel prints. After a sitting
over some groups, store puts their answers in and leaves the other ones as they are.
"""
import glob
import json
import os
import random
import re
import sys
import zipfile
from xml.sax.saxutils import escape, quoteattr

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
CELLS = os.path.join(ROOT, 'spec', 'excel-strings', 'number-formats.tsv')
WIDTH_TEXTS = os.path.join(ROOT, 'spec', 'excel-strings', 'narrow-columns.tsv')
NAMES = os.path.join(ROOT, 'src', 'Rendlio.NumberFormats', 'excel-locale-names.tsv')
NS = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
CT = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/'
      'content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
      '<Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType='
      '"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/'
      'sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override '
      'PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>')
RELS = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/'
        'package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/'
        'relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>')
WRELS = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/'
         'package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/'
         'relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats'
         '.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>')


def write(path, rows, date1904, width=150):
    """rows: (code, kind, value) -> column A, one per row"""
    fmts = {}
    xfs = []
    xfi = {}
    for code, _, _ in rows:
        if code in xfi:
            continue
        if code.startswith('#') and code[1:].isdigit():
            i = int(code[1:])
        else:
            i = 164 + len(fmts)
            fmts[code] = i
        xfi[code] = len(xfs)
        xfs.append(i)
    st = ['<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="%s">' % NS]
    if fmts:
        st.append('<numFmts count="%d">' % len(fmts))
        for c, i in fmts.items():
            st.append('<numFmt numFmtId="%d" formatCode=%s/>' % (i, quoteattr(c)))
        st.append('</numFmts>')
    st.append('<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2">'
              '<fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>'
              '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1">'
              '<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="%d">' % (len(xfs) + 1))
    st.append('<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>')
    for i in xfs:
        st.append('<xf numFmtId="%d" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>' % i)
    st.append('</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>')
    sh = ['<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="%s"><cols><col min="1" max="1" width="%s" '
          'customWidth="1"/></cols><sheetData>' % (NS, width)]
    for n, (code, kind, value) in enumerate(rows, 1):
        s = xfi[code] + 1
        if kind == 's':
            c = '<c r="A%d" s="%d" t="inlineStr"><is><t xml:space="preserve">%s</t></is></c>' % (n, s, escape(value))
        elif kind == 'e':
            c = '<c r="A%d" s="%d" t="e"><v>%s</v></c>' % (n, s, escape(value))
        elif kind == 'b':
            c = '<c r="A%d" s="%d" t="b"><v>%s</v></c>' % (n, s, value)
        else:
            c = '<c r="A%d" s="%d"><v>%s</v></c>' % (n, s, escape(value))
        sh.append('<row r="%d">%s</row>' % (n, c))
    sh.append('</sheetData></worksheet>')
    wb = ('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="%s" xmlns:r="http://schemas.openxmlformats.org/'
          'officeDocument/2006/relationships">%s<sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>'
          % (NS, '<workbookPr date1904="1"/>' if date1904 else ''))
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('[Content_Types].xml', CT)
        z.writestr('_rels/.rels', RELS)
        z.writestr('xl/workbook.xml', wb)
        z.writestr('xl/_rels/workbook.xml.rels', WRELS)
        z.writestr('xl/styles.xml', ''.join(st))
        z.writestr('xl/worksheets/sheet1.xml', ''.join(sh))


# ---------------------------------------------------------------------------------------------- the list
def the_list(groups=()):
    """[code, 1904?, kind, value]: n a number, s a text, b a boolean, e an error"""
    out = []

    def add(group, codes, vals, d=(False,), k='n'):
        if groups and group not in groups:
            return
        for c in ([codes] if isinstance(codes, str) else codes):
            for v in vals:
                for q in d:
                    out.append((c, q, k, str(v)))

    # --- the system date and time
    LD = 'dddd, mmmm dd, yyyy'
    TI = 'h:mm:ss AM/PM'
    sysc = ['[$-F800]' + LD, '[$-F800]dddd\\,\\ mmmm\\ dd\\,\\ yyyy', '[$-F800]', '[$-f800]' + LD, '[$-F400]' + TI,
            '[$-F400]h:mm:ss\\ AM/PM', '[$-F400]', '[$-x-sysdate]' + LD, '[$-x-sysdate]dddd\\,\\ mmmm\\ dd\\,\\ yyyy',
            '[$-x-systime]' + TI, '[$-x-systime]h:mm:ss\\ AM/PM', '[$-x-sysdate]', '[$-x-systime]', '[$-F800]yyyy',
            '[$-F800]0.00', '[$-F800]General', '"x"[$-F800]dddd', '[$-F800]dddd"x"', '[$-F800]' + LD + ';@',
            '[$-F400]' + TI + ';@', '[Red][$-F800]dddd', '[$-F800][Red]dddd', '[$-407][$-F800]dddd',
            '[$-F800][$-407]dddd', '[$-F800]dddd;"neg"', '0.00;[$-F800]dddd', '[$-F800]h:mm', '[$-F400]yyyy',
            '[$-F400]h:mm', '[$-F400]0.00', '[$a-F800]dddd', '[$-1F800]' + LD, '[$-01F800]' + LD, '[$-F800]@',
            '[$-F800]"abc"', '[$-F800]* dddd', '[$-F800]_-dddd', '[$-F800][h]:mm', '[$-F400][h]:mm', '[$-F800]#,##0']
    add('system', sysc, ['44927', '44927.75', '44931.4', '-1', '0', '60'])
    add('system', ['[$-F800]' + LD, '[$-F400]' + TI, '[$-F800]' + LD + ';@', '[$-F800]', '[$-x-sysdate]' + LD], ['abc'], k='s')
    add('system', ['[$-F800]' + LD, '[$-F400]' + TI], ['0', '44927.75', '-1'], d=(True,))
    # --- digits and the sign
    add('digits', ['0.#0', '0.##0', '0.?0', '0.?#0', '#.#0', '0.#?', '0.#0#', '0.0#0', '0.##', '0.#', '#.#', '#.##', '0.???',
                   '0.0?', '0.?#'], ['1', '1.05', '1.005', '0', '-1', '1.5', '0.5', '-0.05'])
    add('digits', ['??0.0', '??.??', '_-??0.0', '??0.00', '???', '?0', '#?0', '?#0', '0?', '#,??0', '?,???', '???,???'],
        ['-1', '-5', '-5000', '-0.5', '0', '5', '12345'])
    add('digits', ['0', '0.0', '0.00', '#,##0.0', '#', '#.0', '#,###', '?', '0%', '0.0%', '0.0E+0', '0;-0', '0.0;(0.0)',
                   '0.0;[Red]0.0', '#;#', '0;(0);"z"', '#,##0_);(#,##0);"-"'],
        ['-0.4', '-0.04', '-0.004', '-0.5', '-0.05', '-0.049', '0.4', '0.5', '-0.6', '-1E-15'])
    add('digits', ['.00', '.0', '.0%', '#.00', '.##', '.??', '.0,', '.', '#.', '0.', '?.', '.0E+0', '..0', '0..0', '0.0.0',
                   '0-0', '000-00-0000', '(000) 000-0000', '0 0', '0"x"0', '0.0"x"0', '0x', '0 "x" 0.0'],
        ['1234.5', '0.5', '-1234.5', '0', '123456789'])
    add('digits', ['#,##0', '#,##0.00', '0,0', '0,000', '#,#', '#,##0.0,', '0,0.0', '0.0,0', '0.,0', '#,#,#', '#,###,##0.000',
                   '000,000', '0000,0', '00,00,000', '#,##,##0'],
        ['0', '5', '1234', '1234567.891', '-1234567', '0.5', '12'])
    add('digits', ['0.000000000000000', '0.00000000000000000000', '0', '#,##0', '0.0', '#,##0.00', '0000000000000000000000'],
        ['123456789012345678', '1.2345678901234567', '0.1', '0.3', '1E+20', '1.5E-10', '2.5', '0.285', '1.005', '1.115',
         '1E+100', '999999999999999.9', '0.0000001'])
    # --- commas that divide
    add('commas', ['#,##0,', '#,##0,,', '0.0,,', '#,##0, "K"', '#,##0,"K"', '#,##0,\\ "K"', '0,.0', '0,.00', '#,##0,%',
                   '0,,"M"', '0.0,"k"', '0.00,,\\ "M"', '0,_)', '0,;(0,)', '#,##0.0, ', '0, ', '0,*x', '0,%', '0,E+0', '0,-',
                   '0,)', '$0,', '#,', '#,,', '?,', '0.0,,,', '0,0,', '0,,.0', '0,0,.0', '0;0,', '0,"a",', '0"a",', '0 ,',
                   '0,a', '0.#,', '0.?,'], ['12345678', '1234', '-1234567', '0', '499', '500'])
    # --- percent
    add('percent', ['0%', '%0', '0%%', '0.0%', '0"%"', '0\\%', '#%', '0 %', '%', '0.%', '0%0', '#,##0%', '"%"0%',
                    '0.00%;-0.00%', '0%;(0%)'], ['0.5', '0.123', '-0.5', '0', '1', '0.005', '0.004999'])
    # --- scientific
    add('scientific', ['0.00E+00', '0.00E-00', '##0.0E+0', '##0.0E-0', '0E+0', '0E-0', '00E+00', '#E+0', '#0.0E+0',
                       '###0.00E+00', '?0.0E+0', '0.0E+000', '0.0E+#', '0.0E+?', '0.0E+?0', '0.##E+00', '0.00e+00',
                       '0.00e-00', '#.##E+0', '0,000E+0', '0.0E+0%', '0.0E+0"x"', '"x"0.0E+0', '(0.0E+0)', '0.0 E+0',
                       '0.0E+ 0', '0.0E+0.0', '0E+0E+0', 'E+0', '.0E+0', '.E+0', '0.0E0', '0.0E +0', '000.0E+0', '0.0,E+0'],
        ['12200000', '0.000123', '0', '-0.00045', '9.999', '1', '1234.5', '999999', '1E+100', '1E-300'])
    # --- fractions
    add('fraction', ['# ?/?', '# ??/??', '# ???/???', '?/?', '??/??', '#/#', '0/0', '# 0/0', '# 00/00', '# ?/2', '# ?/4',
                     '# ?/8', '# ??/16', '# ?/16', '# ?/10', '# ??/100', '?/2', '?/16', '# ?/?0', '# #/#0', '# #/#',
                     '# ##/##', '# ?/0?', '# ?/00', '# ?/? 0', '#?/?', '0 ?/?', '?? ?/?', '# ?/?"x"', '# ?/? ?/?',
                     '0.0 ?/?', '#. ?/?', '# ?/?%', '#,##0 ?/?', '# ?/1234567890', '# ?/0', '# 0/?', '#" "?/?', '#"x"?/?',
                     '# ?"x"/?', '# ?/"x"?', '# ?/ ?', '# ? / ?', '#-?/?', '(# ?/?)', '_(# ?/?_)', '# ????/????', '#   ?/?',
                     '0 0/0', '0 ??/??', '##0 ?/?', '# ??/?', '# ?/??', '# ?/12', '# ?/03', '# ??/30', '?/3', '#/3'],
        ['0.5', '2.5', '0', '5', '-0.5', '-2.5', '0.3875', '0.8', '0.97', '0.26', '3.14159', '-0.02', '0.02', '0.999', '1',
         '1234.5', '0.125', '0.0625', '0.45', '0.55'])
    # --- conditions
    add('condition', ['0.00;[>100]0.00', '0.00;[>100]"big"', '[Red]0.00;[>100]"big"', '0.00;[>100]0.00;"zero"',
                      '0.0;[>100]"big"', '[>100]"big"', '[>100]"big";0', '[>100]"big";[<0]"neg"',
                      '[>100]"big";[<0]"neg";"else"', '[>100]"big";"else";"third"', '[<5]"low";[<10]"mid"',
                      '[>=100]0.0;0.00', '[<0]0;0.0', '[<0]"n"0;[=0]"z";"p"0', '[=1]"one";[=2]"two";0', '[<>0]0;"z"',
                      '[<=0]0;0.0', '[>0]0;[<0]0', '[<0]-0;0', '[<-5]"x"0;0', '[>1]0;[>0]0.0;0.00',
                      '[<100]0;[<1000]0,;0', '[=0]?;0%', '[=0]?;#,##0.00', '[=0]?;[<4.16666666666667][hh]:mm:ss;[hh]:mm',
                      '[<0]"";0%', '[=-5]"m";0', '[>5]0;-0', '[>=0]0.0;[<0]0.00', '0;[=0]"z"', '0;0;[=0]"z"',
                      '0;[<-5]"low"0', '[>100][Red]0;0', '[>.5]0;0.0', '[>1E2]0;0.0', '[> 5]0;0.0', '[>5]@;0',
                      '[<0]0;[>0]0', '0;[>0]0;"t"'],
        ['-5', '0', '5', '7', '12', '100', '150', '-150', '0.7', '1', '2'])
    # --- odd mixtures, each alone
    odd = ['General.', '.General', 'General"x"', '"x"General', 'General %', 'General%', '0General', 'General0',
           'General;General', 'General;-General', 'General;(General)', '[Red]General', 'general', 'GENERAL', 'Gen',
           'General General', '-General', 'General/General', 'General;0', 'General_)', '* General', '[Red][Blue]0',
           '[Color3][Red]0', '[Color57]0', '[Color0]0', '[color3]0', '[COLOR 3]0', '[red]0', '[Rot]0', '[RED]0',
           '[Purple]0', '0[Red]', '0[>5]', '[Red][>5]0', '[>5][>3]0', '*', '_', '0*', '0_', '0*x', '*x0', '*x0*y', '0_x',
           '0__', '0\\', '\\', '""', '"', '0"', 'a', 'x0', 'z', 'N0', '0N', 'E', '0E', 'e', 'n', 'hello', '0 a', '0a',
           '0"a"', '0!', '0:0', '0+0', '0=0', '0<0', '0{0}', '0~', '0^0', '0&0', "0'0", '0;0;0;0;0', ';', '; ', ',', ';;',
           ';;;', '0;', '0;;', '0;;;', '0;0;;@', '$0', '€0', '£0', '¥0', 'CHF0', '0€', '0 €', 'kr0', '0 kr',
           '0 zł', '₹0', '•0', '0 – 0', '0 °', '0°', '0 0', '#,##0.00 €', '0 x', '½0', 'é0', '0é', '日0', '0元', '0日',
           '[$]0', '[$-]0', '[$€]0', '[$€]#,##0.00', '[$EUR]0', '[$EUR ]0', '[$EUR-]0', '[$-0]0', '[$-409', '[]0', '[ ]0',
           '[123]0', '[ENG]0', '[ENG][$-409]d mmmm', '[$-zzz]0', '[$-en-US]d mmmm yyyy', '[$-de-DE]d mmmm yyyy',
           '[$€-de-DE]#,##0.00', '[$-en-US]0.00', '[$-,1]0', '[$-409,1]0', '[$€-x-euro2]0.00', '[$€-x-euro2] #,##0.00',
           '[$-x-euro]0', '0]', '[0', '0/0/0', '0/', '/0', '1', '0 1', '12:0', '0.5', '5', '0,5', '0-5', '0"5"', '0\\5']
    add('odd', odd, ['1234.567', '0', '-5', '44927.75'])
    add('odd', ['[DBNum1]General', '[DBNum1]0', '[DBNum2]0', '[DBNum3]0', '[DBNum4]0', '[DBnum1]0',
                '[DBNum1][$-804]General', '[DBNum2][$-804]General', '[DBNum1][$-411]General',
                '[DBNum1][$-804]yyyy"年"m"月"d"日"', '[$-804]yyyy"年"m"月"d"日"', '[$-411]ggge"年"m"月"d"日"', 'ggge',
                '[$-411]e', 'e', 'ee', 'yyyy e', 'g', 'gg', 'B1mm/dd/yyyy', 'B2mm/dd/yyyy', 'b1yyyy', 'b2yyyy',
                '[$-411]aaa', 'aaa', 'aaaa', '[$-411]aaaa', 'bb', 'bbbb', 'bbb', '[$-41E]d mmm bbbb',
                '[$-1070000]d/mm/yyyy h:mm AM/PM', '[$-D07041E]d mmmm yyyy', '[$-2000401]0', '[$-3000401]0',
                '[$-2000000]0', '[$-1010409]d mmmm yyyy', '[$-010409]dd-mmm-yyyy', '[$-10409]0.00', '[$-3000401]0.0',
                '[$-4000439]0', '[$-1000411]yyyy', '[$-130000]d mmmm yyyy', '[$-800411]yyyy', '[$-804]aaa',
                '[$-804]aaaa', '[$-404]e/m/d', '[$-404]gge"年"m"月"d"日"', '[$-412]yyyy"년" m"월" d"일"'],
        ['1234', '44927.75'])
    # --- letter case
    add('case', ['YYYY-MM-DD', 'DD.MM.YYYY', 'D/M/YY', 'MMMM', 'MMM', 'DDDD', 'DDD', 'HH:MM', 'HH:MM:SS', 'H:MM AM/PM',
                 '[H]:MM', '[HH]:MM:SS', '[MM]:SS', '[SS]', '[S]', 'hh:MM', 'Yyyy', 'yYyY', 'mM', 'HH:mm', 'SS', 'ss.00',
                 'SS.00', 'S.0', 'h:mm am/pm', 'h:mm Am/Pm', 'h:mm aM/pM', 'h:mm a/p', 'h:mm A/P', 'h:mm A/p', 'h:mm a/P',
                 'h AM/PM', 'AM/PM', 'A/P', 'h:mm AM', 'h:mm AMPM', 'GGGE', 'EE', '0e+00', '0.0e-0'],
        ['44927.25', '44927.75', '1.5'])
    # --- dates
    D = ['44927', '44927.4', '44927.5', '44927.75', '44927.99999', '44927.999999', '60', '60.6', '59', '61', '0', '0.4',
         '0.6', '1', '1.5', '-1.75', '-0.4', '-1E-7', '2958465', '2958465.9', '2958465.99999999', '2958466', '2957003',
         '2957004', '1E+15', '366.25']
    add('date', ['m/d/yyyy', 'yyyy-mm-dd', 'dddd', 'ddd d', 'd-mmm-yy', 'mmm-yy', 'yyyy', 'm/d/yyyy h:mm',
                 'yyyy-mm-dd hh:mm:ss', 'dddd, mmmm d, yyyy', 'd', 'h:mm', 'hh:mm:ss.000'], D, d=(False, True))
    add('date', ['y', 'yy', 'yyy', 'yyyy', 'yyyyy', 'yyyyyy', 'm', 'mm', 'mmm', 'mmmm', 'mmmmm', 'mmmmmm', 'mmmmmmm', 'd',
                 'dd', 'ddd', 'dddd', 'ddddd', 'dddddd', 'h', 'hh', 'hhh', 's', 'ss', 'sss', 'm/d', 'd/m', 'mm-dd-yy',
                 'd mmmm yyyy;@', 'm/d/yyyy;@', '[$-409]mmmm d, yyyy;@', 'yyyy"T"hh:mm', 'yyyy\\-mm\\-dd',
                 'yyyy\\-mm\\-dd\\Thh:mm', 'yyyymmdd', 'dmy', 'mdy', 'ddmmyyyy', 'hhmmss', 'h"h"mm', 'd.m.yyyy',
                 'd. mmmm yyyy', 'd,m', 'd-m', 'd m', 'd:m', 'd%', 'yyyy%', 'd/16', 'd 0', '0 d', 'd.0', 'd#', 'd?', 'd@',
                 'm/d/yyyy" "', 'q', 'w', 'ww', 'yyyy-Www', 'd"th"', 'mmm d, yyyy', 'mmm. d', 'd_)', '* d', 'd* yyyy'],
        ['45000.5209', '44927', '2.25'])
    add('date', ['h:mm', 'mm:ss', 'h:m', 'm:s', 'h:m:s', 'hh:mm:ss', 'h:mm:ss.0', 'h:mm:ss.00', 'ss.000', 'ss.0000', 's.0',
                 'ss.', 'ss.0 "s"', 'mm:ss.0', 'm', 'h m', 'h d m', 'h:mm m', 'm h', 'm/d h:m', 'd h:mm', 'h:mm d/m',
                 'h:mm:ss m', 'yyyy m h', 's m', 'm s', 'm d s', 'ss:mm', 'mm:ss:mm', 'h mm mm', 'mmm h', 'h mmm', 'mm.ss',
                 'h.mm', 'hh"h"mm"m"ss"s"', 'h:mm/m', 'ss.0-ss.000', 'ss.000-ss.0', 'h:mm:ss.0 AM/PM', 'AM/PM h:mm',
                 'h:mm:ss AM/PM', 'hh AM/PM', 'h AM/PM m', 'm AM/PM', 'mm AM/PM', 'ss mm', 'ss h mm', 'h ss mm', 'ss.00.00',
                 '0.0 s', 's.0 h'],
        ['0.5', '45000.5209', '0.999999', '0.99999999', '0.00001', '0.75', '0.0423726', '44927.999996', '0.9999884',
         '0.0000116', '0.000005787', '0.5000058'])
    add('date', ['m/d/yyyy;"neg"', 'm/d/yyyy;m/d/yyyy', 'm/d/yyyy;-m/d/yyyy', '0;m/d/yyyy', 'm/d/yyyy;@', 'h:mm;-h:mm',
                 '[$-409]h:mm:ss AM/PM;@'], ['-1', '-1.75', '5', '0', '-0.25'], d=(False, True))
    # --- elapsed
    add('elapsed', ['[h]:mm', '[h]:mm:ss', '[hh]:mm', '[mm]:ss', '[m]:ss', '[s]', '[ss]', '[ss].0', '[ss].00', '[s].000',
                    '[h]', '[m]', '[mm]', '[hhh]:mm', '[hhhh]', '[mmm]', '[sss]', '[h]:[mm]', '[mm]:[h]', '[h]:mm AM/PM',
                    '[h] h:mm AM/PM', '[h] d', '[h] yyyy', 'd [h]', 'd [h]:mm', '[s]:mm', '[h]:mm:ss.0', '[h]:mm:ss.000',
                    '[h]"h"mm', '[h].mm', '[h] m', '[h] mm ss', '[h]:ss', '[m]:h', '[h]:mm;[Red]-[h]:mm', '[h]:mm;@',
                    '[Red][h]:mm', '[h]:mm [h]', '[h]0', '[d]', '[y]', '[yyyy]', '[dd]'],
        ['1.3628125', '1.75', '0', '0.25', '0.99999', '-0.25', '-1.5', '100', '3000000', '9999999', '10000000', '44927.75',
         '0.0006944', '0.00069443', '2958465.5', '2958466', '1E+12'], d=(False, True))
    # --- text
    add('text', ['@', '"a"@"b"', '@@', '0;0;0;@', '0;0;0;"x"', '0;0;0;', '0;0;0', '0;0;0;@"x"', '0.00;;;"--"@"--"', '@;0',
                 '0;@', '0;0;@', '0;@;0', '@;@', '0;@;@', '0;0;@;@', '"Qty: "@', ';;;"hidden"', ';;;@', ';;;', ';;',
                 '"lit"', '"lit";"neg"', '0', 'General', 'General;General;General;"t"', 'General;-General;0;@', '_(@_)',
                 '* @', '@* ', '[Red]@', '@;@;"a"0;"b"0', '"p";"n";"z";"t"', '0;0;0;0', '0;0;0;0.0', '0;0;0;General',
                 '0;0;0;yyyy', '@;0;0', '@;0;0;0', '0;@;0;0', '@ 0', '@ yyyy', '@.', '@,', '@%', '@/', 'm/d/yyyy;@',
                 '[>5]0;@', '"x"0;"y"0;"z";"w"@', ' @ ', '_-@_-', '@\\ '], ['abc'], k='s')
    add('text', ['@', '"a"@"b"', '@@', '"Qty: "@', '0;@', '0;0;@', '_(@_)', '"lit"', '"lit";"neg"', '@"x"', '[Red]@',
                 '@* ', '0;0;0;0', '0;0;0;"x"', '"p";"n";"z";"t"', 'General;-General;0;@', 'm/d/yyyy;@', ';@', '@ 0',
                 '@;0', '0;@;0'], ['5', '0', '-5', '1234.5678901234', '1E+20'])
    add('text', ['0', '@', '0.00;;;"--"@"--"', ';;;', ';;;"x"', '[Red]0', 'm/d/yyyy'], ['1', '0'], k='b')
    # --- fill, pad
    add('fill', ['*x0*y', '_($* #,##0.00_)', '_($* #,##0.00_);_($* (#,##0.00);_($* "-"??_);_(@_)', '$* 0', '0* ', '* 0',
                 '0*-', '**0', '*\\0', '*"x"0', '0.0*x0', '_(* #,##0_);_(* \\(#,##0\\);_(* "-"??_);_(@_)', '_x0', '0_"',
                 '_00', '__0', '_\\0'], ['1234.5', '-1234.5', '0'])
    # --- General
    add('general', ['General', '#0'],
        ['99999999999.5', '-99999999999.5', '99999999999', '100000000000', '-99999999999', '-100000000000', '9999999999.5',
         '-9999999999.5', '12345678901.5', '-12345678901.5', '1234567890.12', '-1234567890.12', '123456789.123456',
         '-123456789.123456', '0.000123456789', '-0.000123456789', '0.0001', '0.00001', '0.000012345', '-0.000012345',
         '0.00012345678901', '0.1', '0.12345678901234', '-0.12345678901234', '1234567890123', '1E+15', '1E-5', '1E+100',
         '-1.23456789E+100', '1.23456789E-100', '1.5E-300', '123456.789012345', '0.99999999999', '9.99999999999',
         '99999.9999999', '1.0000000001', '0.33333333333', '2.5', '1E+11', '99999999999.4', '1E+10', '0.0000999999999',
         '0.00009999999999', '12345.6789012', '1.1E+15', '123456789012345678'])
    # --- built-in ids, implicit in the file
    add('id', ['#%d' % i for i in range(59)],
        ['44927.75', '1234.5', '-1234.5', '0', '0.5'])
    # conditions: which section, and is there a minus
    C = ['>0', '>=0', '<0', '<=0', '=0', '<>0', '>5', '>=5', '<5', '<=5', '=5', '<>5', '>-5', '>=-5', '<-5', '<=-5', '=-5', '<>-5']
    V = ['-20', '-7', '-5', '-3', '-0.2', '0', '3', '5', '20']
    for a in C:
        add('matrix', ['[%s]"A"0.0' % a, '[%s]"A"0.0;"B"0.0' % a, '[%s]"A"0.0;"B"0.0;"C"0.0' % a, '"A"0.0;[%s]"B"0.0' % a,
                       '"A"0.0;[%s]"B"0.0;"C"0.0' % a, '[%s]"A"0.0;"B"0.0;"C"0.0;"T"@' % a, '[%s]"A"0.0;"T"@' % a], V)
    random.seed(7)
    pairs = [(a, b) for a in C for b in C if a != b]
    for a, b in random.sample(pairs, 70) + [('<0', '=0'), ('<0', '>0'), ('>0', '<0'), ('=0', '<0'), ('<5', '<20'), ('>5', '>0')]:
        add('matrix', ['[%s]"A"0.0;[%s]"B"0.0' % (a, b), '[%s]"A"0.0;[%s]"B"0.0;"C"0.0' % (a, b)], V)
    add('matrix', ['0.0', '"A"0.0;"B"0.0', '"A"0.0;"B"0.0;"C"0.0', '"A"0.0;"B"0.0;"C"0.0;@', '"A";"B";"C"', '"A"', '"A";"B"',
                   'General;"B"General', '"A"General', '[>5]"A"General;"B"General', '[<0]"A"General;"B"General', '0.0;;', '0.0;',
                   ';0.0', ';;0.0', '0.0;0.0;', '[>5]0.0;', '[>5];0.0', '[<0];0.0', '[>=5]"A"0;[>=0]"B"0;"C"0'],
        ['-20', '-0.04', '-0.4', '0', '0.04', '3', '5.678'])
    add('matrix', ['[>5]0', '[>5]"x"', '[>5]0%', '[>5]m/d/yyyy', '[<0]m/d/yyyy;0.0', '[<0]h:mm;0.0', '[>5]m/d/yyyy;h:mm',
                   '[<1]h:mm;[h]:mm', '[<0]-h:mm;h:mm', '[<0]-[h]:mm;[h]:mm', '[<0]"-"[h]:mm;[h]:mm', '[h]:mm;-[h]:mm',
                   '[h];-[h]', '[h];[h]', '[m];-[m]', '[s];"n"[s]', '[h];"n"', '[h]"h"', '[h] "h" ', '[h]:mm:ss;-[h]:mm:ss',
                   'h:mm;"-"h:mm', 'yyyy;yyyy', 'yyyy;0', '0;yyyy', '[<0][h]'],
        ['-20', '-0.25', '0', '0.5', '3', '5.678', '-0.000001'], d=(False, True))
    # months or minutes
    add('minute', ['h:mm h:mm', 'h:mm:ss h:mm', 's m s m', 'd/m h:m d/m', 'm:s m:s', 'h y m', 'h m y m', 'h "x" m', 'h mmm m',
                   'h mmm m m', 'h d y m', 'h dd mm', 's d m', 's y m', 'ss h m', 'h s m', 'h s m m', 'm h m', 'm h m m',
                   'h:m:s m', 'm d h:m', 'h:mm AM/PM m', 'h AM/PM mm', 'm m', 'm m s', 'mm mm ss', 'm s m', 'm:s.0', 'm d.m s',
                   'm y s', 'm d s', 'm "x" s', 'm h s', 'm m h', 'y m d h m s', 'yyyymmddhhmmss', 'yymmddhhmm', 'hhmmddmmyyyy',
                   'hh.mm dd.mm.yy', 'hh:mm, dd.mm.yyyy', 'h:mm;@', '[h] m', '[h]:mm m', '[h] d m', '[h] y m', 'm [s]', 'm [ss]',
                   'm:[s]', '[m] m', '[m]:ss m', 'mm:ss mm', 's mm', 's mmm', 'h mmmm', 'AM/PM m', 'm AM/PM h', 'm m m h m',
                   'h:mm-h:mm', 'h:mm"-"h:mm', 'dd.mm. hh:mm-hh:mm', 'hh:mm:ss.000 mm', 's.0 m', 'ss.0 mm', 'm ss.0'],
        ['45061.5209', '44927.0423726'])
    # whole seconds, and where they round
    S = 86400.0
    add('second', ['h:mm:ss', 'h:mm', 'h', 'm/d/yyyy', 'd', 's', '[h]:mm:ss', '[h]:mm', '[h]', '[m]', '[s]', '[mm]:ss', 'h:mm:ss.0',
                   'h:mm:ss.00', 'h:mm:ss.000', 'ss.0', '[ss].0', 'm/d/yyyy h:mm:ss.0', 'h AM/PM', 'mm:ss', 'ss.0 h:mm', 'yyyy h.0'],
        [repr(44927 + x / S) for x in (86399.4, 86399.49, 86399.499, 86399.5, 86399.501, 86399.51, 86399.6, 86399.94, 86399.95,
                                       86399.96, 86399.994, 86399.995, 86399.996, 86399.9994, 86399.9996, 0.49, 0.5, 0.51, 59.5,
                                       59.49, 3599.5, 3599.4, 1.5, 2.5)] +
        [repr(x / S) for x in (0.4, 0.49, 0.499999, 0.5, 0.500001, 0.6, 1.5, 2.5, 3.5, 59.5, 59.4999, 3599.5, 86399.5, 86399.4999,
                               0.05, 0.049, 0.15, 0.25, 0.35, 0.0005, 0.0015, 0.0025, 12.345, 12.3455, 12.34549, 0.95, 0.949)])
    # fractions: which fraction
    random.seed(11)
    fv = [repr(round(random.random(), n)) for n in (2, 3, 4, 5, 9, 15) for _ in range(25)] + \
         [repr(a / b) for a, b in ((1, 3), (2, 3), (1, 7), (22, 7), (5, 11), (7, 12), (11, 13), (13, 17), (1, 97), (96, 97), (355, 113),
                                   (1, 101), (100, 101), (499, 500), (1, 999), (998, 999), (1, 1000), (1, 1001), (1, 64), (63, 64))]
    add('approx', ['# ?/?', '# ??/??', '# ???/???', '??/??', '# ????/????', '# ?????/?????'], fv)
    add('blank', ['# #/?', '# ?/#', '# ?#/?', '# #?/??', '# 0?/??', '# ?0/??', '# ??/?0', '# ??/0?', '# ??/#0', '# ??/0#', '#"ab"?/?',
                  '#"ab"#/?', '#"ab"0/?', '#_x?/?', '#* ?/?', '0"ab"?/?', '?"ab"?/?', '# ?/?_x', '#" and "?/?', '0" and "?/?',
                  '# ?/? "in"', '#\\ ?/?', '#-??/16', '0-0/16', '#,##0 ??/??', '#,### ?/?', '00 ?/?', '#0 ?/?', '#? ?/?', '# ?/2 ',
                  '# ?/"2"', '0/8', '#/8', '?/8', '??/8', '00/8', '# 0/8', '# #/8', '# ?/100', '# #/100', '"$"# ?/?', '($# ?/?)',
                  '# ?/?;-# ?/?', '# ?/?;(# ?/?)', '# ?/?;[Red]-# ?/?', '# ??/??;# ??/??', '+# ?/?;-# ?/?;0'],
        ['0.5', '2.5', '0', '5', '-0.5', '-2.5', '0.02', '-0.02', '0.97', '12.34', '1234.25'])
    # the minus sign and what is left of the number
    add('minus', ['"lit"', '"x"0', '0"x"', '"a"0"b"', '(0)', '[Red]0', '_-0', '* 0', '0%', '"x"0%', '$#,##0.00', '"$"#,##0.00',
                  '[$$-409]#,##0.00', '[$€-2]\\ #,##0.00', '\\-0', '-0', '- 0', '+0', '+0;-0', '#', '"x"#', '#%', '0.0E+0', '"x"0.00E+00',
                  '# ?/?', '"x"# ?/?', 'General', '"x"General', 'General"x"', '@', '0;@', '"x"0;@', '"x"0;;', '"x"0;;;', '0.00_)',
                  '_($* #,##0.00_)', '#,##0.00\\ _€', '0,', '"x"0.0,', '0.0,,"M"', '00000', '000-000', '\\(0\\)', '.0', '"x".0'],
        ['-0.4', '-0.004', '-0.5', '-1', '-1234.5', '-1E-9', '-499', '-49999'])
    # locales in words, and odd ones
    add('tag', ['[$a-b-409]0', '[$-fr-FR]mmmm', '[$-ro-RO]mmmm', '[$-ro-RO]dddd', '[$-RO-ro]mmmm', '[$-ro]mmmm', '[$-xx-YY]mmmm', '[$-fr]mmmm',
                '[$-de]mmmm', '[$-en-US]mmmm', '[$-en-US]h:mm AM/PM', '[$-en-US]h:mm:ss AM/PM;@', '[$-en-US]d-mmm-yy;@',
                '[$-en-US]mmmmm-yy;@', '[$-en-US]mmmm d, yyyy;@', '[$-de-DE]d. mmmm yyyy;@', '[$-de-DE]#,##0.00', '[$-en-US,200]0',
                '[$-409,200]0', '[$-ar-SA,200]0', '[$-ja-JP-x-gannen]ggge"年"m"月"d"日"', '[$-ja-JP-x-gannen]ggge"年"m"月"d"日";@',
                '[$-ja-JP-x-gannen,80]ggge"年"m"月"d"日";@', '[$-th-TH,107]d mmmm yyyy', '[$-,200]0', '[$-,107]d mmmm yyyy', '[$-en-GB]mmmm',
                '[$-sr-Latn-RS]mmmm', '[$-zh-Hans-CN]mmmm', '[$-ca-ES-valencia]mmmm', '[$-ru-RU]d mmmm yyyy', '[$-ru-RU-x-genlower]d mmmm yyyy',
                '[$-x-sysdate]yyyy;@', '[$-x-SYSDATE]yyyy', '[$-X-sysdate]yyyy', '[$-x-foo]mmmm', '[$-x-sysdate,1]yyyy', '[$-F800,1]yyyy',
                '[$€-x-euro1]0.00', '[$€-1]0.00', '[$€-2]0.00', '[$€-2]\\ #,##0.00', '[$USD]\\ 0', '[$-$]0', '[$$]0', '[$$-en-US]#,##0.00',
                '[$₽-419]0', '[$CHF-807]\\ #,##0.00', '[$-1]mmmm', '[$-7]mmmm', '[$-9]mmmm', '[$-19]mmmm', '[$-400]mmmm', '[$-800]mmmm',
                '[$-C00]mmmm', '[$-1000]mmmm', '[$-7F]mmmm', '[$-0]mmmm', '[$-FFFF]mmmm', '[$-ABCD]mmmm', '[$-99]mmmm', '[$-123456789]mmmm',
                '[$-00000409]mmmm', '[$-000000409]mmmm', '[$-80000409]mmmm', '[$-F0000409]0', '[$-409 ]mmmm', '[$- 409]mmmm', '[$-409]mmmm[$-407]mmmm',
                '[$-407]mmmm[$-409]mmmm', 'mmmm[$-407]mmmm', '[$-407]mmmm;@', '[$-407]mmmm" "[$€-407]', '0[$-407]', '[$-407]General', '[$-407]@',
                '[$-404]mmmm', '[$-804]mmmm', '[$-411]mmmm', '[$-FC19]d mmmm yyyy', '[$-FC19]dd mmmm yyyy г/.', '[$-FC22]d mmmm yyyy', '[$-FC23]d mmmm yyyy',
                '[$-FC15]d mmmm yyyy', '[$-F419]d mmmm yyyy', '[$-FC05]d mmmm yyyy', '[$-FC1A]d mmmm yyyy', '[$-19]d mmmm yyyy'],
        ['45061.75', '1234.5'])
    # numerals and calendars in the high bits
    for nn in ('01', '02', '03', '04', '05', '06', '07', '08', '09', '0A', '0B', '0C', '0D', '0E', '0F', '10', '11', '12', '13', '14', '1B', '1E', '20'):
        add('high', ['[$-%s000409]0.0' % nn.lstrip('0'), '[$-%s000000]0' % nn.lstrip('0')], ['1234567890'])
    for cc in ('01', '02', '03', '04', '05', '06', '07', '08', '09', '0A', '0B', '0C', '0D', '0E', '0F', '10', '13', '17', '80'):
        add('high', ['[$-%s0409]d mmmm yyyy' % cc.lstrip('0'), '[$-%s0409]0.0' % cc.lstrip('0'), '[$-1%s0409]d mmmm yyyy' % cc], ['45061.75'])
    # error values and booleans through a text section
    add('errbool', ['0', '@', '"x"@', '0;0;0;"--"@', ';;;', '[Red]@', 'm/d/yyyy;@', '0;-0;0;', '"x"', '0;0;0;"t"'], ['#N/A', '#DIV/0!'], k='e')
    add('errbool', ['0;0;0;"--"@', ';;;', '0;-0;0;', '"x"', '0;0;0;"t"', '0;@', '"x"@', '@"x"', '0;0', '0;', ';', ';;', '[Red]"x"@', 'm/d/yyyy;@',
                    '0;0;0;General', '@@', '* @', '0;0;0;0'], ['1', '0'], k='b')
    add('errbool', ['0;0;0;General', '0;0;0;"a"General', 'General', '"x"General', 'General"x"', '0;"b"', '"x"0', '[>5]0', '[>5]0;0', '[>5]0;0;"t"',
                    '0;0;0;"a"@"b"@', ';', ';;', ';;;', '0;', '@"a";', ''], ['abc'], k='s')
    add('errbool', ['', ' ', '  ', '@ ', '" "', '\\ ', ' 0', '0 ', '"x";"y"', 'General;', 'General;;', ';General'], ['5', '-5', '0'])
    # --- what was left open
    add('rest', ['[Red]', '0.00;[Red]', '[$-409]', '[Red];0', '0;[>5]', '0;0;[Red]', '[$-409];0', '0.0;[$-409]', '[$-2000000]0" 5"',
              '[$-2000000]0\\5', '[$-2000000]"7"0', '[$-2000000]General', '[$-2000000]m/d/yyyy', '[$-2000000]h:mm "3"', '[$-2000000]# ?/?',
              '[$-2000000]0.00E+00', '[$-2000000]0%', '[$-zh-TW]mmmm', '[$-zh-CN]mmmm', '[$-es-ES]mmm', '[$-es-ES_tradnl]mmm', '[$-pt-PT]mmm',
              '[$-nb-NO]mmm', '[$-no-NO]mmm', '[$-sr-RS]mmm', '[$-en-US-x-foo]mmm', '[$-409]A/P', 'A/P', '[$-809]h:mm a/p', '[$-411]h:mm a/p',
              '[$-411]h:mm A/P', '[$-en-US]h:mm A/P', '[$-0]h:mm A/P', '[$€-407]h:mm A/P', '[$-F800]h:mm A/P', '"x"[$-409]', '[$-409]"x"', '0[Red]',
              '[$-404]e', '[$-404]g', '[$-404]gg', '[$-404]ggg', '[$-412]e', '[$-412]ggge', '[$-804]ggge', '[$-411]g', '[$-411]gg', '[$-411]ggg',
              '[$-411]ee', '[$-411]e', '[$-411]gge', '[$-411]ge.m.d', '[$-411]yyyy', '[$-411]bbbb', '[$-41E]yyyy', '[$-41E]e', 'aaa', 'aaaaa', 'aa', 'aaaaaa',
              'yyyy aaa', '0aaa', 'aaa0', 'Aaa', 'AAA', 'AAAA', '[$-804]AAA', 'B1yyyy', 'b1yyyy"x"', 'yyyyB1', 'eeee', 'eee', 'E', 'yyyye', 'ebb', 'B', 'bbbbb'],
        ('45061.75', '1234.5', '-5', '0'))
    # --- the usual codes of a Romanian Excel
    add('ro', ('0.0E+0;(0.0E+0)', '0.0;-0.0;', '"A"0.0;[>=0]"B"0.0;"C"0.0', '#,##0.00 "RON"', '#,##0.00 lei', '#,##0.00\\ "lei";[Red]\\-#,##0.00\\ "lei"',
              '#,##0.00\\ [$lei-418]', '[$-418]d\\ mmmm\\ yyyy;@', '[$-418]d\\-mmm\\-yy;@', '[$-418]mmmm\\-yy;@', '[$-418]dddd\\,\\ d\\ mmmm\\ yyyy;@',
              '[$-ro-RO]d mmmm yyyy', '#,##0.00_ ;[Red]\\-#,##0.00\\ ', '#,##0_ ;\\-#,##0\\ ', '_-* #,##0.00\\ _l_e_i_-;\\-* #,##0.00\\ _l_e_i_-;_-* "-"??\\ _l_e_i_-;_-@_-'),
        ('45061.75', '1234.5', '-1234.5', '0', '-0.004'))
    # --- every character as it stands
    chars = [chr(c) for c in range(33, 127)] + [chr(c) for c in range(0xA1, 0x100)] + list('ĂăÂâÎîȘșȚțŁłŐőŘřŠšŽžΩαЖжאب你あ가–—‘’“”„•…‰€™−≤≥≠√∞°²³µ½¼¾►★✓')
    add('char', [t for c in chars for t in ('0' + c, c + '0', c, 'yyyy' + c, c + 'yyyy', c + 'General')], ['45061.75', '-5'])
    # --- fractions at the ends: values past what a double holds, long denominators, a slash between digits
    add('edge', ['# ?/?%', '?/?%', '# ?/?%%', '#/5', '# ?/5', '# ?/16%', '?/16%', '?/100', '# ?/?', '# ??/??%'],
        ['0.5', '5', '1E+305', '1E+306', '1E+307', '-1E+307', '1.7976931348623157E+308'])
    add('edge', ['# ?/%s' % n for n in ('1000', '1024', '9999', '10000', '32767', '32768', '32769', '65535', '65536', '99999', '100000',
                                        '123456789', '1000000000', '9999999999')] + ['?/32768', '#/32768'],
        ['0.5', '0.25', '2.5', '-0.75', '0'])
    add('edge', ['?/?', '??/??', '0/0', '?/2', '?/100', '#/3', '# ?/?', '# ?/2'],
        ['16383.5', '16384', '20000', '32767', '32768', '40000', '65535', '65536', '99999', '100000', '1234567', '999999999', '2147483647', '2147483647.5', '2147483648', '4294967296',
         '12345678901', '327.67', '327.68', '655.36', '-20000', '-2147483648'])
    add('edge', ['24/7', '1/2', '-1/2', '1 1/2', '1/2"x"', '"x"1/2', '24/7%', '24//7', '1/2/3', '20/7', '10/5', '24/70', '5/', '/5', '/1',
                 '"Q"/1', '1"Q"/1', '1 /2', '1/ 2', '[Red]24/7', '24/7;-24/7', '0;24/7', '[$-409]1/2', '24/7@', '1.5/2'],
        ['5', '-5', '0', '0.5'])
    return list(dict.fromkeys(out))


def implicit(code):
    return code.startswith('#') and code[1:].isdigit()


# ---------------------------------------------------------------------------------------------- the locales
# the first weekday the month needs, so that twelve cells show twelve months and all seven days
FIRST = (44927, 44958, 44986, 45017, 45047, 45078, 45108, 45139, 45170, 45200, 45231, 45261)
DATES = [str(s + ((m % 7) - (s - 44927) % 7) % 7 + (0.25 if m % 2 == 0 else 0.75)) for m, s in enumerate(FIRST)]
LOCALE_CODE = '[$-%s]mmmm"|"mmm"|"dddd"|"ddd"|"h" "AM/PM'
LCIDS = ['%04X' % (region * 0x400 + language) for language in range(1, 0x93) for region in range(1, 0x15)]
LATER = ['%04X' % (region * 0x400 + 0x0A) for region in range(0x15, 0x20)]  # only Spanish has more
GENITIVE = ['FC%02X' % language for language in range(1, 0x93)]
WIDTHS = ('1', '2', '3', '4', '5', '6', '7', '8', '8.43', '9.140625', '10', '11', '12', '13', '14', '15', '16', '18', '20', '22', '25', '30', '60', '150')
WIDTH_VALUES = (
    '0.00001 0.000012345 0.0001 0.00012345 0.001234567 0.1 0.123456789 0.0000001 0.00000123 1.5E-10 1.23456789E-7 '
    '0.000099999999 0.00009 0.00000999999999 1E-9 1E-10 1E-11 1.2345678E-9 123456 1234567 12345678 123456789 1234567890 '
    '12345678901 123456789012 1.5 12.345678 1234.56789 123456.789 1234567.891 0.333333333333 66.6666666666 1E+10 1E+15 '
    '1.23E+20 -0.00001 -0.000012345 -1234567.891 -0.333333333333 0.00010001 3.0000001E-5').split()
WIDTH_ROWS = [('General', 'n', v) for v in WIDTH_VALUES] + [
    ('0.00', 'n', '1234.567'), ('m/d/yyyy', 'n', '44927'), ('m/d/yyyy', 'n', '-1'), ('0.00', 'b', '1'), ('0.00', 'e', '#DIV/0!'), ('0.00', 'e', '#N/A'),
    ('@', 'n', '1234.567'), ('@', 'n', '1234567890'), ('"Qty: "@', 'n', '5000000'), ('General', 's', 'abcdefghij'), ('*x0*y', 'n', '5')]


def put(folder, name, rows, date1904=False, width=150):
    os.makedirs(folder, exist_ok=True)
    write(os.path.join(folder, name + '.xlsx'), rows, date1904, width)
    with open(os.path.join(folder, name + '.rows.json'), 'w', encoding='utf-8') as f:
        json.dump(rows, f, ensure_ascii=False)


def answers(folder, pattern='*'):
    for path in sorted(glob.glob(os.path.join(folder, pattern + '.rows.json'))):
        rows = json.load(open(path, encoding='utf-8'))
        texts = json.load(open(path.replace('.rows.json', '.read.json'), encoding='utf-8'))
        assert len(rows) == len(texts), path
        for row, text in zip(rows, texts):
            yield os.path.basename(path), row, text


def groups_of(top):
    return json.load(open(os.path.join(top, 'load', 'groups.json'), encoding='utf-8'))


def verb_write(top, *groups):
    codes = [c for c in dict.fromkeys(c for c, _, _, _ in the_list(groups)) if not implicit(c)]
    folder = os.path.join(top, 'load')
    os.makedirs(folder, exist_ok=True)
    json.dump(groups, open(os.path.join(folder, 'groups.json'), 'w', encoding='utf-8'))
    for i, c in enumerate(codes):
        write(os.path.join(folder, '%04d.xlsx' % i), [(c, 'n', '1')], False)
    json.dump(codes, open(os.path.join(folder, 'codes.json'), 'w', encoding='utf-8'), ensure_ascii=False)
    if groups:
        print(len(codes), 'codes')
        return
    for n in range(0, len(LCIDS), 150):
        put(os.path.join(top, 'read'), 'locale-%04d' % n, [(LOCALE_CODE % i.lstrip('0'), 'n', d) for i in LCIDS[n:n + 150] for d in DATES])
    put(os.path.join(top, 'read'), 'locale-later', [(LOCALE_CODE % i, 'n', d) for i in LATER for d in DATES])
    put(os.path.join(top, 'read'), 'locale-genitive', [(LOCALE_CODE.replace('mmmm', 'd mmmm', 1) % i, 'n', d) for i in GENITIVE for d in DATES])
    for w in WIDTHS:
        put(os.path.join(top, 'read'), 'width-%06.2f' % float(w), WIDTH_ROWS, width=w)
    print(len(codes), 'codes,', len(LCIDS) + len(LATER), 'locale ids')


def verb_chunks(top):
    codes = json.load(open(os.path.join(top, 'load', 'codes.json'), encoding='utf-8'))
    refused = {c for i, c in enumerate(codes)
               if open(os.path.join(top, 'load', '%04d.load' % i), encoding='utf-8').read().startswith('refused')}
    json.dump(sorted(refused), open(os.path.join(top, 'refused.json'), 'w', encoding='utf-8'), ensure_ascii=False)
    for date1904 in (False, True):
        by = {}
        for c, d, k, v in the_list(groups_of(top)):
            if d == date1904 and c not in refused:
                by.setdefault(c, []).append((c, k, v))
        for n in range(0, len(by), 150):
            put(os.path.join(top, 'read'), '%s-%03d' % ('d1904' if date1904 else 'd1900', n // 150),
                [r for c in list(by)[n:n + 150] for r in by[c]], date1904)
    print(len(refused), 'codes refused')


# Windows' own names of the locales .NET gives no LCID, and of the ones it calls otherwise
TAGS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'fs02-locale-tags.tsv')


def verb_store(top):
    read = os.path.join(top, 'read')
    # the cells: one line per code and date system, then value and text by turns
    lines = {}
    partial = bool(groups_of(top))
    if partial:
        for line in open(CELLS, encoding='utf-8', newline='').read().split('\n')[2:-1]:
            code, system, *cells = line.split('\t')
            lines[code, system == '1904'] = dict(zip(cells[::2], cells[1::2]))
    for name, (code, kind, value), text in answers(read, 'd19*'):
        if code in ('#41', '#42', '#43', '#44') or re.search(r'(?<![\\_])\*', re.sub(r'"[^"]*"', '', code)):
            continue  # a fill is as long as its column
        text = '#' if len(text) > 100 and set(text) == {'#'} else text
        assert not set('\t\n\r') & set(code + value + text), code
        lines.setdefault((code, name[:5] == 'd1904'), {})[('' if kind == 'n' else kind + ':') + value] = text
    os.makedirs(os.path.dirname(CELLS), exist_ok=True)
    with open(CELLS, 'w', encoding='utf-8', newline='') as f:
        f.write('# What Excel prints. Written by tools/oracle-probe/fs02_number_formats.py; never edited by hand.\n')
        f.write('# code\tdate system\tvalue\ttext\tvalue\ttext ...   (s: text, b: boolean, e: error; a text of one # is a cell full of them)\n')
        for (code, date1904), cells in lines.items():
            f.write(code + '\t' + ('1904' if date1904 else '1900') + '\t' + '\t'.join(a + '\t' + b for a, b in cells.items()) + '\n')
    print(len({code for code, _ in lines}), 'codes,', len(lines), 'lines,', sum(map(len, lines.values())), 'cells')
    if partial:
        return

    # columns too narrow for what they hold
    table = {}
    for name, (code, kind, value), text in answers(read, 'width-*'):
        table.setdefault((code, ('' if kind == 'n' else kind + ':') + value), []).append(text)
    with open(WIDTH_TEXTS, 'w', encoding='utf-8', newline='') as f:
        f.write('# What Excel prints in Calibri 11 by the width of the column in characters.\n'
                '# Written by tools/oracle-probe/fs02_number_formats.py; never edited by hand.\n')
        f.write('code\tvalue\t' + '\t'.join(sorted(WIDTHS, key=float)) + '\n')
        for (code, value), texts in table.items():
            f.write(code + '\t' + value + '\t' + '\t'.join('#' if len(x) > 40 and set(x) == {'#'} else x for x in texts) + '\n')

    # the locales Excel knows: the ones it does not know print English
    tags = dict(x.rstrip('\n').split('\t') for x in open(TAGS, encoding='utf-8') if not x.startswith('#'))
    cells = {}
    for _, (code, _, _), text in answers(read, 'locale-*'):
        cells.setdefault(re.match(r'\[\$-([0-9A-F]+)\]', code)[1].zfill(4), []).append(text.split('|'))
    names = {}
    for i, c in cells.items():
        days = [None] * 7
        short = [None] * 7
        for m, x in enumerate(c):
            days[m % 7], short[m % 7] = x[2], x[3]
        half = [re.sub(r'^\d+ ', '', x[4]) for x in c[:2]]
        month = [re.sub(r'^\d+ ', '', x[0]) if i.startswith('FC') else x[0] for x in c]
        names[i] = ['|'.join(month), '|'.join(x[1] for x in c), '|'.join(days), '|'.join(short)] + half
    for i in [i for i in names if i.startswith('FC')]:
        base = '%04X' % (0x400 + int(i[2:], 16))
        if base in tags and names[i][0] not in (names[base][0], names['0409'][0]):
            names[i] = names[i][:2] + names[base][2:]
            tags[i] = tags[base] + '-x-genlower'
    unnamed = [i for i in names if i not in tags and names[i] != names['0409'] and not i.startswith('FC')]
    if unnamed:
        print('no tag for', ' '.join(unnamed))
    with open(NAMES, 'w', encoding='utf-8', newline='') as f:
        f.write('# The month, day and AM/PM names Excel prints for a [$-LCID] modifier (FS-02 section 15).\n'
                '# Written by tools/oracle-probe/fs02_number_formats.py; never edited by hand.\n'
                '# LCID\ttag\tmonths\tabbreviated months\tdays from Sunday\tabbreviated days\tAM\tPM\n')
        for i in sorted((i for i in names if i in tags), key=lambda x: int(x, 16)):
            f.write('\t'.join([i, tags[i]] + names[i]) + '\n')
    print(sum(i in tags for i in names), 'locales')


if __name__ == '__main__':
    if len(sys.argv) < 3 or 'verb_' + sys.argv[1] not in globals() or (len(sys.argv) > 3 and sys.argv[1] != 'write'):
        sys.exit(__doc__)
    globals()['verb_' + sys.argv[1]](*sys.argv[2:])
