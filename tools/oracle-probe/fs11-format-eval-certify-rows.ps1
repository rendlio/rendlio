#Requires -Version 7
<#
.SYNOPSIS
    The row tables the FS-11 §6 certification fixtures are authored from — data only, dot-sourced
    by `fs11-format-eval-certify.ps1`.

.DESCRIPTION
    Split out of the driver so the inventory reads as a table rather than as the top of a script.
    `{r}` is the row the expression lands on, substituted when the sheet is written, so inserting a
    row never renumbers the ones below it. `Text` defaults to the formula without its leading `=`;
    a row states it only where the two deliberately differ, which is the clock rows and nowhere
    else.

    `Verdict` defaults to `certified` and is overridden, per row, by what the measurement actually
    found. A row reading `not-certified` is a MEASURED mismatch with an entry in
    the unpublished discovery note RE-1153-certification; it is never a guess, and the certification
    suite asserts this column from both sides.
#>

# --- logical -------------------------------------------------------------------------------------

$LogicalRows = @(
    @{ In = @($true, $true);         Formula = '=AND(A{r},B{r})';                      Functions = 'AND';                Note = 'both TRUE' }
    @{ In = @($true, $false);        Formula = '=AND(A{r},B{r})';                      Functions = 'AND';                Note = 'one FALSE' }
    @{ In = @($true, $false, $true); Formula = '=AND(A{r},B{r},C{r})';                 Functions = 'AND';                Note = 'three operands' }
    @{ In = @(1, 0);                 Formula = '=AND(A{r},B{r})';                      Functions = 'AND';                Note = 'numbers coerced to logicals' }
    @{ In = @($false, $false);       Formula = '=OR(A{r},B{r})';                       Functions = 'OR';                 Note = 'both FALSE' }
    @{ In = @($false, $true);        Formula = '=OR(A{r},B{r})';                       Functions = 'OR';                 Note = 'one TRUE' }
    @{ In = @($true);                Formula = '=NOT(A{r})';                           Functions = 'NOT';                Note = 'negation' }
    @{ In = @(5, 3);                 Formula = '=IF(A{r}>B{r},"bigger","smaller")';    Functions = 'IF';                 Note = 'text branches' }
    @{ In = @(5, 3);                 Formula = '=IF(A{r}<B{r},A{r},B{r})';             Functions = 'IF';                 Note = 'number branches' }
    @{ In = @(1, 0);                 Formula = '=IFERROR(A{r}/B{r},"caught")';         Functions = 'IFERROR';            Note = 'the error arm' }
    @{ In = @(1, 4);                 Formula = '=IFERROR(A{r}/B{r},"caught")';         Functions = 'IFERROR';            Note = 'the value arm' }
    @{ In = @('=1/0');               Formula = '=IFERROR(A{r},"caught")';              Functions = 'IFERROR';            Note = 'a CACHED #DIV/0! as the input (FS-11 section 2.7 a)' }
    @{ In = @('=NA()');              Formula = '=IFNA(A{r},"absent")'; Text = '_xlfn.IFNA(A{r},"absent")'; Functions = 'IFNA'; Note = 'a CACHED #N/A as the input. A file stores the function with the prefix _xlfn., which is not part of its name' }
    @{ In = @(7);                    Formula = '=IFNA(A{r},"absent")'; Text = '_xlfn.IFNA(A{r},"absent")'; Functions = 'IFNA'; Note = 'the value arm, with the same prefix' }
    @{ In = @($null);                Formula = '=ISBLANK(A{r})';                       Functions = 'ISBLANK';            Note = 'a genuinely empty cell' }
    @{ In = @(0);                    Formula = '=ISBLANK(A{r})';                       Functions = 'ISBLANK';            Note = 'zero is not blank' }
    @{ In = @(5);                    Formula = '=ISNUMBER(A{r})';                      Functions = 'ISNUMBER';           Note = 'a number' }
    @{ In = @('five');               Formula = '=ISNUMBER(A{r})';                      Functions = 'ISNUMBER';           Note = 'text is not a number' }
    @{ In = @('five');               Formula = '=ISTEXT(A{r})';                        Functions = 'ISTEXT';             Note = 'text' }
    @{ In = @(5);                    Formula = '=ISTEXT(A{r})';                        Functions = 'ISTEXT';             Note = 'a number is not text' }
    @{ In = @('=1/0');               Formula = '=ISERROR(A{r})';                       Functions = 'ISERROR';            Note = 'a cached error' }
    @{ In = @(5);                    Formula = '=ISERROR(A{r})';                       Functions = 'ISERROR';            Note = 'a number is not an error' }
    @{ In = @($true);                Formula = '=ISLOGICAL(A{r})';                     Functions = 'ISLOGICAL';          Note = 'a boolean' }
    @{ In = @(1);                    Formula = '=ISLOGICAL(A{r})';                     Functions = 'ISLOGICAL';          Note = 'one is not TRUE' }
    @{ In = @();                     Formula = '=AND(TRUE(),NOT(FALSE()))';            Functions = 'AND,TRUE,NOT,FALSE'; Note = 'the two nullary constants' }
    @{ In = @();                     Formula = '=OR(FALSE(),TRUE())';                  Functions = 'OR,TRUE,FALSE';      Note = 'the two nullary constants again' }
    @{ In = @(3, 4);                 Formula = '=IF(AND(A{r}>0,B{r}>0),"both","not")'; Functions = 'IF,AND';             Note = 'nesting' }
    @{ In = @(3, -4);                Formula = '=IF(OR(A{r}<0,B{r}<0),"some","none")'; Functions = 'IF,OR';              Note = 'nesting' }
    @{ In = @('=1/0');               Formula = '=ISERR(A{r})';                         Functions = 'ISERR';              Note = 'a cached #DIV/0!' }
    @{ In = @('=NA()');              Formula = '=ISERR(A{r})';                         Functions = 'ISERR';              Note = '#N/A is the one error it does not count' }
    @{ In = @('=NA()');              Formula = '=ISNA(A{r})';                          Functions = 'ISNA';               Note = 'a cached #N/A' }
    @{ In = @('=1/0');               Formula = '=ISNA(A{r})';                          Functions = 'ISNA';               Note = 'another error is not #N/A' }
    @{ In = @();                     Formula = '=NA()';                                Functions = 'NA';                 Note = 'the error itself' }
    @{ In = @(5);                    Formula = '=ISNONTEXT(A{r})';                     Functions = 'ISNONTEXT';          Note = 'a number' }
    @{ In = @('five');               Formula = '=ISNONTEXT(A{r})';                     Functions = 'ISNONTEXT';          Note = 'text' }
    @{ In = @($null);                Formula = '=ISNONTEXT(A{r})';                     Functions = 'ISNONTEXT';          Note = 'an empty cell is no text' }
    @{ In = @('five', $true);        Formula = '=AND(A{r}:B{r})';                      Functions = 'AND';                Note = 'over a range a text does not count' }
    @{ In = @('five', $null, 0);     Formula = '=OR(A{r}:C{r})';                       Functions = 'OR';                 Note = 'nor do a text and an empty cell here' }
    @{ In = @($false);               Formula = '=AND(A{r},1/0)';                       Functions = 'AND';                Note = 'every argument is looked at, so the error is the answer' }
    @{ In = @($null, 5);             Formula = '=IF(A{r},B{r})';                       Functions = 'IF';                 Note = 'the branch left out is FALSE' }
)

# --- math ----------------------------------------------------------------------------------------

$MathRows = @(
    @{ In = @(17, 5);                Formula = '=MOD(A{r},B{r})';                      Functions = 'MOD';                Note = 'positive dividend' }
    @{ In = @(-17, 5);               Formula = '=MOD(A{r},B{r})';                      Functions = 'MOD';                Note = 'negative dividend takes the divisor sign' }
    @{ In = @(-7.5);                 Formula = '=ABS(A{r})';                           Functions = 'ABS';                Note = 'negative' }
    @{ In = @(2.345, 2);             Formula = '=ROUND(A{r},B{r})';                    Functions = 'ROUND';              Note = 'two places' }
    @{ In = @(2.5, 0);               Formula = '=ROUND(A{r},B{r})';                    Functions = 'ROUND';              Note = 'half away from zero, positive' }
    @{ In = @(-2.5, 0);              Formula = '=ROUND(A{r},B{r})';                    Functions = 'ROUND';              Note = 'half away from zero, negative' }
    @{ In = @(2.341, 2);             Formula = '=ROUNDUP(A{r},B{r})';                  Functions = 'ROUNDUP'; Verdict = 'not-certified'; Note = 'away from zero, positive. MEASURED: Excel saved 2.3499999999999996 and the engine answers 2.35 — one ulp apart. FS-11 OPEN-9 is the formatting scope tolerance question and its documented fallback is bit-identical, so this row is a mismatch rather than a rounding detail' }
    @{ In = @(-2.341, 2);            Formula = '=ROUNDUP(A{r},B{r})';                  Functions = 'ROUNDUP'; Verdict = 'not-certified'; Note = 'away from zero, negative. MEASURED: -2.3499999999999996 against -2.35, the same ulp' }
    @{ In = @(2.349, 2);             Formula = '=ROUNDDOWN(A{r},B{r})';                Functions = 'ROUNDDOWN';          Note = 'toward zero, positive' }
    @{ In = @(-2.349, 2);            Formula = '=ROUNDDOWN(A{r},B{r})';                Functions = 'ROUNDDOWN';          Note = 'toward zero, negative' }
    @{ In = @(-2.9);                 Formula = '=INT(A{r})';                           Functions = 'INT';                Note = 'floors rather than truncates' }
    @{ In = @(2.9);                  Formula = '=INT(A{r})';                           Functions = 'INT';                Note = 'positive' }
    @{ In = @(3, 9, 1, 5);           Formula = '=MIN(A{r}:D{r})';                      Functions = 'MIN';                Note = 'over a range' }
    @{ In = @(3, 9, 1, 5);           Formula = '=MAX(A{r}:D{r})';                      Functions = 'MAX';                Note = 'over a range' }
    @{ In = @(3, 9, 1, 5);           Formula = '=SUM(A{r}:D{r})';                      Functions = 'SUM';                Note = 'over a range' }
    @{ In = @(1.1, 2.2, 3.3);        Formula = '=SUM(A{r}:C{r})';                      Functions = 'SUM';                Note = 'binary floating point — the bit-identity edge' }
    @{ In = @();                     Formula = '=SUM($J$2:$J$11)';                     Functions = 'SUM';                Note = 'the shared value block' }
    @{ In = @();                     Formula = '=SUMIF($K$2:$K$11,"a",$J$2:$J$11)';    Functions = 'SUMIF';              Note = 'text criterion, separate sum range' }
    @{ In = @(5);                    Formula = '=SUMIF($J$2:$J$11,">="&A{r})';         Functions = 'SUMIF';              Note = 'criterion built by concatenation' }
    @{ In = @();                     Formula = '=SUMIFS($J$2:$J$11,$K$2:$K$11,"b")';   Functions = 'SUMIFS';             Note = 'one criterion pair' }
    @{ In = @(0);                    Formula = '=SUMIFS($J$2:$J$11,$J$2:$J$11,">="&A{r},$K$2:$K$11,"a")'; Functions = 'SUMIFS'; Note = 'two criterion pairs, one concatenated' }
    @{ In = @();                     Formula = '=SUMPRODUCT($J$2:$J$6,$J$7:$J$11)';    Functions = 'SUMPRODUCT';         Note = 'two equal-length vectors' }
    @{ In = @();                     Formula = '=COUNT($J$2:$J$11)';                   Functions = 'COUNT';              Note = 'numbers only' }
    @{ In = @();                     Formula = '=COUNTA($K$2:$K$11)';                  Functions = 'COUNTA';             Note = 'text counts' }
    @{ In = @();                     Formula = '=COUNTIF($K$2:$K$11,"a")';             Functions = 'COUNTIF';            Note = 'text criterion' }
    @{ In = @(0);                    Formula = '=COUNTIF($J$2:$J$11,">"&A{r})';        Functions = 'COUNTIF';            Note = 'criterion built by concatenation' }
    @{ In = @();                     Formula = '=COUNTIFS($K$2:$K$11,"c",$J$2:$J$11,">0")'; Functions = 'COUNTIFS';      Note = 'two criterion pairs' }
    @{ In = @();                     Formula = '=AVERAGE($J$2:$J$11)';                 Functions = 'AVERAGE';            Note = 'the shared value block' }
    @{ In = @(3, 9, 1, 5);           Formula = '=AVERAGE(A{r}:D{r})';                  Functions = 'AVERAGE';            Note = 'over a range' }
    @{ In = @();                     Formula = '=SUM(A:A)';                            Functions = 'SUM'; Verdict = 'not-certified'; Note = 'WHOLE-COLUMN reference. MEASURED: Excel saved 12.945 and the engine answers 12.944999999999995 — the reference itself resolves (COUNTA(A:A) below agrees exactly); what differs is float ACCUMULATION over twenty terms, which is FS-11 OPEN-9' }
    @{ In = @();                     Formula = '=COUNTA(A:A)';                         Functions = 'COUNTA';             Note = 'WHOLE-COLUMN reference, the header text included' }
    @{ In = @();                     Formula = '=MIN($J$2:$J$11)';                     Functions = 'MIN';                Note = 'negative minimum' }
    @{ In = @();                     Formula = '=MAX($J$2:$J$11)';                     Functions = 'MAX';                Note = 'the shared value block' }
    @{ In = @($null, 2.1);           Formula = '=ROUNDUP(B{r},0)';                     Functions = 'ROUNDUP';            Note = 'to a whole number, positive. From here on column A stays empty, because two rows above read all of it' }
    @{ In = @($null, -2.1);          Formula = '=ROUNDUP(B{r},0)';                     Functions = 'ROUNDUP';            Note = 'to a whole number, negative' }
    @{ In = @($null, 2.341, 2);      Formula = '=ROUNDUP(B{r},C{r})=2.35';             Functions = 'ROUNDUP';            Note = 'the last bit of rows 8 and 9 does not show in a comparison, which reads fifteen digits' }
    @{ In = @($null, -2.9);          Formula = '=TRUNC(B{r})';                         Functions = 'TRUNC';              Note = 'toward zero where INT goes down' }
    @{ In = @($null, 2.349, 2);      Formula = '=TRUNC(B{r},C{r})';                    Functions = 'TRUNC';              Note = 'two places' }
    @{ In = @($null, 3, $null, 5);   Formula = '=COUNTBLANK(A{r}:D{r})';               Functions = 'COUNTBLANK';         Note = 'two empty cells of four' }
    @{ In = @($null, 2);             Formula = '=LARGE($J$2:$J$11,B{r})';              Functions = 'LARGE';              Note = 'the second largest' }
    @{ In = @($null, 2);             Formula = '=SMALL($J$2:$J$11,B{r})';              Functions = 'SMALL';              Note = 'the second smallest' }
    @{ In = @($null, 99);            Formula = '=SMALL($J$2:$J$11,B{r})';              Functions = 'SMALL';              Note = 'more than there are, so #NUM!' }
    @{ In = @();                     Formula = '=MEDIAN($J$2:$J$11)';                  Functions = 'MEDIAN';             Note = 'an even count: the mean of the middle two' }
    @{ In = @($null, 9, 1, 5);       Formula = '=MEDIAN(B{r}:D{r})';                   Functions = 'MEDIAN';             Note = 'an odd count' }
    @{ In = @($null, 7);             Formula = '=RANK(B{r},$J$2:$J$11)';               Functions = 'RANK';               Note = 'counted from the largest' }
    @{ In = @($null, 7);             Formula = '=RANK(B{r},$J$2:$J$11,1)';             Functions = 'RANK';               Note = 'counted from the smallest' }
    @{ In = @($null, 8);             Formula = '=RANK(B{r},$J$2:$J$11)';               Functions = 'RANK';               Note = 'a number that is not among them, so #N/A' }
    @{ In = @($null, 4);             Formula = '=ISEVEN(B{r})';                        Functions = 'ISEVEN';             Note = 'the stripes of a table: ISEVEN(ROW())' }
    @{ In = @($null, -3.7);          Formula = '=ISODD(B{r})';                         Functions = 'ISODD';              Note = 'the part after the point does not count' }
    @{ In = @();                     Formula = '=SUMPRODUCT(($K$2:$K$11="a")*$J$2:$J$11)'; Functions = 'SUMPRODUCT';     Note = 'a comparison cell by cell, the usual form' }
    @{ In = @($null, $null);         Formula = '=COUNTIF($J$2:$J$11,B{r})';            Functions = 'COUNTIF';            Note = 'an empty criterion cell is the number 0' }
    @{ In = @($null, 1000000);       Formula = '=INT(B{r}*1.1)';                       Functions = 'INT';                Note = '1.1 million, one bit short of it: INT reads fifteen digits' }
)

# --- date ----------------------------------------------------------------------------------------
#
# `In1904` marks the rows the second, small workbook repeats under FS-01 §4.4's other epoch. Every
# row whose answer is a SERIAL is in it; the rows that return a component (DAY, MONTH, WEEKDAY) are
# there too, because reading a serial back is exactly what the epoch changes.

$DateRows = @(
    @{ In = @();                     Formula = '=DATE(2026,9,11)';        Text = 'TODAY()';       Functions = 'TODAY';  Note = 'CLOCK ROW: the helper states the reference date literally; the engine binds TODAY() to R (FS-11 section 2.7 d)'; In1904 = $true }
    @{ In = @();                     Formula = '=DATE(2026,9,11)';        Text = 'NOW()';         Functions = 'NOW';    Note = 'CLOCK ROW: NOW() is R at midnight UTC, so it carries no fractional part'; In1904 = $true }
    @{ In = @();                     Formula = '=DATE(2026,9,11)+7';      Text = 'TODAY()+7';     Functions = 'TODAY';  Note = 'CLOCK ROW: arithmetic on the bound date' }
    @{ In = @(2026, 9, 11);          Formula = '=DATE(A{r},B{r},C{r})';                Functions = 'DATE';               Note = 'the serial of an ordinary date'; In1904 = $true }
    @{ In = @(2026, 13, 1);          Formula = '=DATE(A{r},B{r},C{r})';                Functions = 'DATE';               Note = 'month 13 rolls into the next year' }
    @{ In = @(2026, 9, 0);           Formula = '=DATE(A{r},B{r},C{r})';                Functions = 'DATE';               Note = 'day 0 is the last day of the previous month' }
    @{ In = @([datetime]'2026-09-11'); Formula = '=DAY(A{r})';                         Functions = 'DAY';                Note = 'component of a serial'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11'); Formula = '=MONTH(A{r})';                       Functions = 'MONTH';              Note = 'component of a serial'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11'); Formula = '=YEAR(A{r})';                        Functions = 'YEAR';               Note = 'component of a serial'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11', 1); Formula = '=WEEKDAY(A{r},B{r})';             Functions = 'WEEKDAY';            Note = 'return type 1 — Sunday is 1'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11', 2); Formula = '=WEEKDAY(A{r},B{r})';             Functions = 'WEEKDAY';            Note = 'return type 2 — Monday is 1 (the Gantt weekend rule uses it)'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11', 3); Formula = '=WEEKDAY(A{r},B{r})';             Functions = 'WEEKDAY';            Note = 'return type 3 — Monday is 0' }
    @{ In = @([datetime]'2026-09-11'); Formula = '=WEEKDAY(A{r})';                     Functions = 'WEEKDAY';            Note = 'the omitted return type defaults to 1' }
    @{ In = @([datetime]'2026-09-11', 1); Formula = '=WEEKNUM(A{r},B{r})';             Functions = 'WEEKNUM';            Note = 'weeks begin on Sunday' }
    @{ In = @([datetime]'2026-09-11', 2); Formula = '=WEEKNUM(A{r},B{r})';             Functions = 'WEEKNUM';            Note = 'weeks begin on Monday' }
    @{ In = @([datetime]'2026-09-11', 0); Formula = '=EOMONTH(A{r},B{r})';             Functions = 'EOMONTH';            Note = 'end of this month'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11', -1); Formula = '=EOMONTH(A{r},B{r})';            Functions = 'EOMONTH';            Note = 'end of the previous month' }
    @{ In = @([datetime]'2026-09-11', 3); Formula = '=EDATE(A{r},B{r})';               Functions = 'EDATE';              Note = 'three months on'; In1904 = $true }
    @{ In = @([datetime]'2026-01-31', 1); Formula = '=EDATE(A{r},B{r})';               Functions = 'EDATE';              Note = 'a month end that has no 31st to land on' }
    @{ In = @('="2026-09-11"');      Formula = '=DATEVALUE(A{r})';                     Functions = 'DATEVALUE';          Note = 'an ISO date as TEXT — the input is a formula because Value2 would parse a bare date string into a serial'; In1904 = $true }
    @{ In = @('="not a date"');      Formula = '=DATEVALUE(A{r})';                     Functions = 'DATEVALUE';          Note = 'text that is not a date, so #VALUE!' }
    @{ In = @([datetime]'2026-09-11', 5); Formula = '=WORKDAY(A{r},B{r})';             Functions = 'WORKDAY';            Note = 'five working days on, weekends skipped'; In1904 = $true }
    @{ In = @([datetime]'2026-09-11', -5); Formula = '=WORKDAY(A{r},B{r})';            Functions = 'WORKDAY';            Note = 'five working days back' }
    @{ In = @([datetime]'2026-09-01', [datetime]'2026-09-30'); Formula = '=NETWORKDAYS(A{r},B{r})'; Functions = 'NETWORKDAYS'; Note = 'a whole month of working days' }
    @{ In = @([datetime]'2026-09-30', [datetime]'2026-09-01'); Formula = '=NETWORKDAYS(A{r},B{r})'; Functions = 'NETWORKDAYS'; Note = 'reversed bounds are negative' }
    @{ In = @();                     Formula = '=WEEKDAY(DATE(2026,9,11),2)';          Functions = 'WEEKDAY,DATE';       Note = 'the Gantt weekend rule, with its own literal date' }
)

# --- text ----------------------------------------------------------------------------------------

$TextRows = @(
    @{ In = @([datetime]'2026-09-11'); Formula = '=TEXT(A{r},"yyyy-mm-dd")';           Functions = 'TEXT';               Note = 'an ISO date format' }
    @{ In = @(1234.5678);            Formula = '=TEXT(A{r},"0.00")';                   Functions = 'TEXT';               Note = 'fixed decimals, rounded' }
    @{ In = @(1234567);              Formula = '=TEXT(A{r},"#,##0")';                  Functions = 'TEXT';               Note = 'a thousands separator' }
    @{ In = @([datetime]'2026-09-11'); Formula = '=TEXT(A{r},"[$-409]mmm")';           Functions = 'TEXT'; Verdict = 'not-certified'; Note = 'an explicit en-US locale id. MEASURED: Excel saves "Sep"; the engine answers "46276" — it does not recognise the [$-409] prefix and falls back to the serial' }
    @{ In = @(0.1234);               Formula = '=TEXT(A{r},"0.0%")';                   Functions = 'TEXT'; Verdict = 'not-certified'; Note = 'a percentage. MEASURED: Excel saves "12.3%"; the engine answers "12%" — the fractional digit of the format is dropped' }
    @{ In = @([datetime]'2026-09-11'); Formula = '=TEXT(A{r},"mm/dd/yyyy")';           Functions = 'TEXT';               Note = 'a US date format' }
    @{ In = @(2.5);                  Formula = '=TEXT(A{r},"0")';                      Functions = 'TEXT';               Note = 'a half rounds away from zero' }
    @{ In = @('Hello');              Formula = '=LEN(A{r})';                           Functions = 'LEN';                Note = 'character count' }
    @{ In = @('Hello', 3);           Formula = '=LEFT(A{r},B{r})';                     Functions = 'LEFT';               Note = 'a prefix' }
    @{ In = @('Hello');              Formula = '=LEFT(A{r})';                          Functions = 'LEFT';               Note = 'the omitted count defaults to one' }
    @{ In = @('Hello', 2);           Formula = '=RIGHT(A{r},B{r})';                    Functions = 'RIGHT';              Note = 'a suffix' }
    @{ In = @('Hello', 2, 3);        Formula = '=MID(A{r},B{r},C{r})';                 Functions = 'MID';                Note = 'a middle run' }
    @{ In = @('Hello', 4, 99);       Formula = '=MID(A{r},B{r},C{r})';                 Functions = 'MID';                Note = 'a count past the end is truncated, not an error' }
    @{ In = @('Hello');              Formula = '=UPPER(A{r})';                         Functions = 'UPPER';              Note = 'upper case' }
    @{ In = @('HeLLo');              Formula = '=LOWER(A{r})';                         Functions = 'LOWER';              Note = 'lower case' }
    @{ In = @('  pad  ');            Formula = '=TRIM(A{r})';                          Functions = 'TRIM';               Note = 'leading and trailing spaces go' }
    @{ In = @('a  b');               Formula = '=TRIM(A{r})';                          Functions = 'TRIM';               Note = 'interior runs collapse to one space' }
    @{ In = @('a', 'b');             Formula = '=CONCATENATE(A{r},B{r})';              Functions = 'CONCATENATE';        Note = 'two arguments' }
    @{ In = @('x', 'y', 'z');        Formula = '=CONCATENATE(A{r},B{r},C{r})';         Functions = 'CONCATENATE';        Note = 'three arguments' }
    @{ In = @('a', 'b');             Formula = '=A{r}&B{r}';                           Functions = '';                   Note = 'the & OPERATOR — certifies no function name, so it adds nothing to the profile' }
    @{ In = @('abc', 'ABC');         Formula = '=EXACT(A{r},B{r})';                    Functions = 'EXACT';              Note = 'case matters to EXACT where it does not to =' }
    @{ In = @('abc', 'abc');         Formula = '=EXACT(A{r},B{r})';                    Functions = 'EXACT';              Note = 'identical' }
    @{ In = @('hello world', 'o');   Formula = '=FIND(B{r},A{r})';                     Functions = 'FIND';               Note = 'case-sensitive, first hit' }
    @{ In = @('hello world', 'O');   Formula = '=FIND(B{r},A{r})';                     Functions = 'FIND';               Note = 'no case-insensitive hit, so #VALUE!' }
    @{ In = @('hello world', 'O');   Formula = '=SEARCH(B{r},A{r})';                   Functions = 'SEARCH';             Note = 'case-insensitive, first hit' }
    @{ In = @('hello world', 'o', '0'); Formula = '=SUBSTITUTE(A{r},B{r},C{r})';       Functions = 'SUBSTITUTE';         Note = 'every occurrence' }
    @{ In = @('hello world', 'o', '0', 2); Formula = '=SUBSTITUTE(A{r},B{r},C{r},D{r})'; Functions = 'SUBSTITUTE';       Note = 'the nth occurrence only' }
    @{ In = @('="123.5"');           Formula = '=VALUE(A{r})';                         Functions = 'VALUE';              Note = 'a numeral as TEXT — a formula, because Value2 would store a bare "123.5" as the number' }
    @{ In = @('not a number');       Formula = '=VALUE(A{r})';                         Functions = 'VALUE';              Note = 'text that is not a numeral, so #VALUE!' }
    @{ In = @([datetime]'2026-09-11'); Formula = '=TEXT(A{r},"ddd")';                  Functions = 'TEXT';               Note = 'the day of the week, as a calendar heads its columns' }
    @{ In = @([datetime]'2026-09-11'); Formula = '=TEXT(A{r},"mmmm")';                 Functions = 'TEXT';               Note = 'the month' }
    @{ In = @(1234.5678);            Formula = '=TEXT(A{r},"#,##0.00")';               Functions = 'TEXT';               Note = 'thousands and decimals' }
    @{ In = @(0.125);                Formula = '=TEXT(A{r},"0%")';                     Functions = 'TEXT';               Note = 'a whole percentage' }
)

# --- lookup --------------------------------------------------------------------------------------

$LookupRows = @(
    @{ In = @(3);                    Formula = '=INDEX($K$2:$K$11,A{r})';              Functions = 'INDEX';              Note = 'one-dimensional, by position' }
    @{ In = @(2, 3);                 Formula = '=INDEX($J$2:$L$11,A{r},B{r})';         Functions = 'INDEX';              Note = 'two-dimensional' }
    @{ In = @(30);                   Formula = '=MATCH(A{r},$J$2:$J$11,0)';            Functions = 'MATCH';              Note = 'match type 0 — exact' }
    @{ In = @(35);                   Formula = '=MATCH(A{r},$J$2:$J$11,1)';            Functions = 'MATCH';              Note = 'match type 1 — largest value at most the key, ascending data' }
    @{ In = @(35);                   Formula = '=MATCH(A{r},$W$2:$W$11,-1)';           Functions = 'MATCH';              Note = 'match type -1 — smallest value at least the key, DESCENDING data' }
    @{ In = @(5);                    Formula = '=MATCH(A{r},$J$2:$J$11,0)';            Functions = 'MATCH';              Note = 'below the range, exact, so #N/A' }
    @{ In = @(40);                   Formula = '=VLOOKUP(A{r},$J$2:$L$11,2,FALSE)';    Functions = 'VLOOKUP';            Note = 'exact match' }
    @{ In = @(45);                   Formula = '=VLOOKUP(A{r},$J$2:$L$11,3,TRUE)';     Functions = 'VLOOKUP';            Note = 'approximate match on SORTED data' }
    @{ In = @(45);                   Formula = '=VLOOKUP(A{r},$N$2:$O$6,2,TRUE)';      Functions = 'VLOOKUP';            Note = 'approximate match on UNSORTED data — what Excel saved is recorded, not reasoned about' }
    @{ In = @(999);                  Formula = '=VLOOKUP(A{r},$J$2:$L$11,2,FALSE)';    Functions = 'VLOOKUP';            Note = 'no exact match, so #N/A' }
    @{ In = @(3);                    Formula = '=HLOOKUP(A{r},$Q$1:$U$2,2,FALSE)';     Functions = 'HLOOKUP';            Note = 'exact match across a row' }
    @{ In = @(3.5);                  Formula = '=HLOOKUP(A{r},$Q$1:$U$2,2,TRUE)';      Functions = 'HLOOKUP';            Note = 'approximate match across a row' }
    @{ In = @();                     Formula = '=ROW($J$5)';                           Functions = 'ROW';                Note = 'an explicit reference' }
    @{ In = @();                     Formula = '=ROW()';                               Functions = 'ROW';                Note = 'NO argument — the answer IS the origin, so this row pins where the expression was anchored' }
    @{ In = @();                     Formula = '=COLUMN($J$5)';                        Functions = 'COLUMN';             Note = 'an explicit reference' }
    @{ In = @();                     Formula = '=COLUMN()';                            Functions = 'COLUMN';             Note = 'NO argument — column E is 5, so this row pins the origin column' }
    @{ In = @();                     Formula = '=ROWS($J$2:$L$11)';                    Functions = 'ROWS';               Note = 'the height of a range' }
    @{ In = @();                     Formula = '=COLUMNS($J$2:$L$11)';                 Functions = 'COLUMNS';            Note = 'the width of a range' }
    @{ In = @(2);                    Formula = '=CHOOSE(A{r},"x","y","z")';            Functions = 'CHOOSE';             Note = 'the second of three' }
    @{ In = @(30);                   Formula = '=INDEX($L$2:$L$11,MATCH(A{r},$J$2:$J$11,0))'; Functions = 'INDEX,MATCH'; Note = 'the idiom the templates actually use' }
)

# --- operators -----------------------------------------------------------------------------------
#
# Every row here certifies an OPERATOR, so the `functions` column is empty throughout and this
# family adds nothing to `scopes.formatting`. What it adds is the coercion evidence FS-11 §2.7 (a)
# points at: what a Blank, a boolean, a numeral-as-text and a cached error do inside arithmetic and
# comparison "is the engine's semantics, which §6 rule 1's certification fixtures settle".

$OperatorRows = @(
    @{ In = @(5, 5);                 Formula = '=A{r}=B{r}';                           Functions = '';                   Note = 'equality' }
    @{ In = @(5, 6);                 Formula = '=A{r}<>B{r}';                          Functions = '';                   Note = 'inequality' }
    @{ In = @(5, 6);                 Formula = '=A{r}<B{r}';                           Functions = '';                   Note = 'less than' }
    @{ In = @(5, 5);                 Formula = '=A{r}<=B{r}';                          Functions = '';                   Note = 'less than or equal' }
    @{ In = @(7, 6);                 Formula = '=A{r}>B{r}';                           Functions = '';                   Note = 'greater than' }
    @{ In = @(7, 7);                 Formula = '=A{r}>=B{r}';                          Functions = '';                   Note = 'greater than or equal' }
    @{ In = @(7, 6);                 Formula = '=A{r}+B{r}';                           Functions = '';                   Note = 'addition' }
    @{ In = @(7, 6);                 Formula = '=A{r}-B{r}';                           Functions = '';                   Note = 'subtraction' }
    @{ In = @(7, 6);                 Formula = '=A{r}*B{r}';                           Functions = '';                   Note = 'multiplication' }
    @{ In = @(7, 2);                 Formula = '=A{r}/B{r}';                           Functions = '';                   Note = 'division' }
    @{ In = @(2, 10);                Formula = '=A{r}^B{r}';                           Functions = '';                   Note = 'exponentiation' }
    @{ In = @(50);                   Formula = '=A{r}%';                               Functions = '';                   Note = 'the postfix percent operator' }
    @{ In = @('ab', 'cd');           Formula = '=A{r}&B{r}';                           Functions = '';                   Note = 'string concatenation' }
    @{ In = @(7);                    Formula = '=-A{r}';                               Functions = '';                   Note = 'unary minus' }
    @{ In = @(2, 3, 4);              Formula = '=A{r}+B{r}*C{r}';                      Functions = '';                   Note = 'precedence: * binds tighter than +' }
    @{ In = @(2, 3, 4);              Formula = '=(A{r}+B{r})*C{r}';                    Functions = '';                   Note = 'parentheses override it' }
    @{ In = @(2);                    Formula = '=-A{r}^2';                             Functions = '';                   Note = 'precedence: unary minus binds TIGHTER than ^ in Excel, so this is (-2)^2' }
    @{ In = @($null, 5);             Formula = '=A{r}+B{r}';                           Functions = '';                   Note = 'a Blank coerces to 0 in arithmetic' }
    @{ In = @($null);                Formula = '=A{r}&"x"';                            Functions = '';                   Note = 'a Blank coerces to the empty string in concatenation' }
    @{ In = @($null);                Formula = '=A{r}=0';                              Functions = '';                   Note = 'a Blank compares equal to 0' }
    @{ In = @($null);                Formula = '=A{r}=""';                             Functions = '';                   Note = 'and equal to the empty string' }
    @{ In = @($true, 1);             Formula = '=A{r}+B{r}';                           Functions = '';                   Note = 'TRUE coerces to 1 in arithmetic' }
    @{ In = @($true);                Formula = '=A{r}=1';                              Functions = '';                   Note = 'a boolean never equals a number' }
    @{ In = @('="5"', 5);            Formula = '=A{r}+B{r}';                           Functions = '';                   Note = 'a numeral as TEXT coerces in arithmetic' }
    @{ In = @('="5"', 5);            Formula = '=A{r}=B{r}';                           Functions = '';                   Note = 'a text never equals a number' }
    @{ In = @('abc', 1);             Formula = '=A{r}+B{r}';                           Functions = '';                   Note = 'text that is not a numeral gives #VALUE!' }
    @{ In = @(1, 0);                 Formula = '=A{r}/B{r}';                           Functions = '';                   Note = 'gives #DIV/0!' }
    @{ In = @('=NA()', 1);           Formula = '=A{r}+B{r}';                           Functions = '';                   Note = 'a cached #N/A propagates' }
    @{ In = @('=NOSUCHFUNCTION()');  Formula = '=A{r}&""';                             Functions = '';                   Note = 'a cached #NAME? propagates through a concatenation' }
    @{ In = @('b', 'a');             Formula = '=A{r}>B{r}';                           Functions = '';                   Note = 'text ordering' }
    @{ In = @('a', 'A');             Formula = '=A{r}=B{r}';                           Functions = '';                   Note = 'text equality is case-insensitive' }
    @{ In = @($true, $false);        Formula = '=A{r}>B{r}';                           Functions = '';                   Note = 'boolean ordering' }
    @{ In = @(5, 'a');               Formula = '=A{r}<B{r}';                           Functions = '';                   Note = "Excel's cross-type ordering: every number sorts below every text" }
    @{ In = @('a', $true);           Formula = '=A{r}<B{r}';                           Functions = '';                   Note = 'and every text below every boolean' }
    @{ In = @(0.1, 0.2, 0.3);        Formula = '=A{r}+B{r}=C{r}';                      Functions = '';                   Note = 'a comparison reads fifteen digits' }
    @{ In = @(0.1, 0.2);             Formula = '=(A{r}+B{r})&""';                      Functions = '';                   Note = 'and a number becomes a text of fifteen digits' }
)

# --- the families, and the blocks each sheet needs beside its rows --------------------------------

$Families = @(
    @{
        Name  = 'logical'
        Sheet = 'Logical'
        Rows  = $LogicalRows
        Block = @()
    }
    @{
        Name  = 'math'
        Sheet = 'Math'
        Rows  = $MathRows

        # The shared value/category block every SUMIF/COUNTIF row reads. J is deliberately mixed in
        # sign and magnitude, and K repeats three category labels unevenly, so a criterion that
        # matched everything and one that matched nothing give different answers.
        Block = @(
            @{ At = 'J2'; Values = @(10, -4.5, 7, 0, 3.25, -8, 12, 5, -1, 6) }
            @{ At = 'K2'; Values = @('a', 'b', 'a', 'c', 'b', 'a', 'c', 'b', 'a', 'c') }
        )
    }
    @{
        Name  = 'date'
        Sheet = 'Date'
        Rows  = $DateRows
        Block = @()
    }
    @{
        Name  = 'text'
        Sheet = 'Text'
        Rows  = $TextRows
        Block = @()
    }
    @{
        Name  = 'lookup'
        Sheet = 'Lookup'
        Rows  = $LookupRows

        # Four blocks, because the four lookup shapes need four different data layouts: a sorted
        # vertical table (J:L), an UNSORTED one (N:O) for the approximate-match edge row, a
        # horizontal one (Q:U) for HLOOKUP, and a DESCENDING column (W) for match type -1.
        Block = @(
            @{ At = 'J2'; Values = @(10, 20, 30, 40, 50, 60, 70, 80, 90, 100) }
            @{ At = 'K2'; Values = @('a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j') }
            @{ At = 'L2'; Values = @(1, 2, 3, 4, 5, 6, 7, 8, 9, 10) }
            @{ At = 'N2'; Values = @(50, 10, 90, 30, 70) }
            @{ At = 'O2'; Values = @('p', 'q', 'r', 's', 't') }
            @{ At = 'Q1'; Values = @(1, 2, 3, 4, 5); Across = $true }
            @{ At = 'Q2'; Values = @('one', 'two', 'three', 'four', 'five'); Across = $true }
            @{ At = 'W2'; Values = @(100, 90, 80, 70, 60, 50, 40, 30, 20, 10) }
        )
    }
    @{
        Name  = 'operators'
        Sheet = 'Operators'
        Rows  = $OperatorRows
        Block = @()
    }
)
