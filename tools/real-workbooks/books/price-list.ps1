# A price list of about thirty pages: a cover, 24 groups that each begin on a new page, repeated titles.
param($book, $pictures)

$cover = $book.Worksheets.Item(1)
$cover.Name = 'Cover'
$book.Application.ActiveWindow.DisplayGridlines = $false
$ink = Rgb 34 60 52
$green = Rgb 78 120 90
$dice = @{ state = 31415 }

$groups = @(
    @('HB', 'Hand tools for beds and borders', @('Trowel', 'Hand fork', 'Dibber', 'Weeding knife', 'Bulb planter')), @('LG', 'Long tools', @('Spade', 'Digging fork', 'Border spade', 'Hoe', 'Rake')),
    @('CU', 'Cutting tools', @('Secateurs', 'Loppers', 'Hedge shears', 'Pruning saw', 'Grafting knife')), @('WA', 'Watering', @('Watering can', 'Hose', 'Spray gun', 'Hose reel', 'Tap connector')),
    @('IR', 'Drip irrigation', @('Drip hose', 'Dripper', 'Pressure reducer', 'End cap', 'Timer')), @('PO', 'Pots, terracotta', @('Pot, standard', 'Pot, long', 'Bowl', 'Saucer', 'Pot feet')),
    @('PL', 'Pots, recycled plastic', @('Pot, round', 'Pot, square', 'Trough', 'Hanging basket', 'Insert')), @('SO', 'Soil and compost', @('Potting soil', 'Seed compost', 'Bark mulch', 'Clay granules', 'Sharp sand')),
    @('FE', 'Fertiliser', @('Horn meal', 'Liquid feed', 'Tomato feed', 'Lawn feed', 'Lime')), @('SE', 'Seeds, vegetables', @('Carrot', 'Lettuce', 'Bean', 'Tomato', 'Pumpkin')),
    @('SF', 'Seeds, flowers', @('Cornflower', 'Poppy', 'Sunflower', 'Marigold', 'Wild meadow')), @('SH', 'Seeds, herbs', @('Basil', 'Parsley', 'Dill', 'Coriander', 'Thyme')),
    @('BU', 'Bulbs and tubers', @('Tulip', 'Daffodil', 'Crocus', 'Dahlia', 'Gladiolus')), @('FR', 'Fruit trees', @('Apple', 'Pear', 'Plum', 'Cherry', 'Quince')),
    @('BE', 'Berry bushes', @('Red currant', 'Blackcurrant', 'Gooseberry', 'Raspberry', 'Blueberry')), @('RO', 'Roses', @('Climbing rose', 'Shrub rose', 'Bed rose', 'Ground cover rose', 'Tea rose')),
    @('SU', 'Supports', @('Bamboo cane', 'Trellis', 'Obelisk', 'Tree stake', 'Plant tie')), @('PR', 'Protection', @('Fleece', 'Netting', 'Snail collar', 'Winter mat', 'Shade cloth')),
    @('GH', 'Greenhouses and frames', @('Cold frame', 'Greenhouse', 'Shelf', 'Vent opener', 'Heater')), @('RB', 'Raised beds', @('Raised bed kit', 'Corner post', 'Liner', 'Vole mesh', 'Seat board')),
    @('CO', 'Composting', @('Compost bin', 'Worm farm', 'Aerator', 'Starter', 'Sieve')), @('BI', 'Birds and insects', @('Nesting box', 'Feeder', 'Bird bath', 'Insect hotel', 'Bat box')),
    @('CL', 'Clothing', @('Gloves', 'Rubber boots', 'Apron', 'Sun hat', 'Knee pads')), @('LI', 'Light and decoration', @('Solar lamp', 'Lantern', 'Fire bowl', 'Wind chime', 'Garden sign')))
$sizes = 'small', 'medium', 'large', '10 cm', '15 cm', '20 cm', '30 cm', '60 cm', '1 l', '5 l', '10 l', '2 m', '5 m', '25 m'
$finish = 'standard', 'green', 'grey', 'natural', 'stainless steel', 'with handle', 'extra strong', 'set of 3', 'set of 10', 'organic'

$list = New-Sheet $book 'Price list'
Style $list.Cells @{ font = 'Calibri'; size = 10 }
Widths $list A 11, 47, 11, 8, 11, 11, 11
$rows = [Collections.Generic.List[object]]::new()
$rows.Add(@('Article', 'Description', 'Pack', 'VAT', 'from 1', 'from 10', 'from 50'))
$heads = @()
foreach ($group in $groups) {
    $rows.Add(@("$($group[1])", '', '', '', '', '', ''))
    $heads += $rows.Count
    $count = Roll $dice 52 76
    for ($at = 1; $at -le $count; $at++) {
        $price = [Math]::Round((Roll $dice 120 9800) / 100.0 * 20) / 20
        $row = $rows.Count + 1
        $rows.Add(@("$($group[0])-$('{0:0000}' -f (1000 + 7 * $at))", "$(Pick $dice $group[2]), $(Pick $dice $sizes), $(Pick $dice $finish)", (Pick $dice '1 pc', '1 pc', '1 pc', '5 pcs', '10 pcs', 'bag'), ($group[0] -in 'SE', 'SH', 'FR', 'BE' ? 0.026 : 0.081), $price, "=ROUND(E$row*0.93*20,0)/20", "=ROUND(E$row*0.86*20,0)/20"))
    }
}
Put $list 'A1' $rows.ToArray()
$last = $rows.Count
Style $list.Range("D2:D$last") @{ format = '0.0%'; across = 'Center'; color = (Rgb 110 110 110) }
Style $list.Range("E2:G$last") @{ format = '#,##0.00' }
Style $list.Range("C2:C$last") @{ across = 'Center' }
Style $list.Range('A1:G1') @{ bold = $true; fill = $ink; color = (Rgb 255 255 255); height = 20; down = 'Center' }
Style $list.Range('C1:G1') @{ across = 'Center' }
Border $list.Range("A2:G$last") 'InsideH' 'Hair' (Rgb 180 190 184)
foreach ($head in $heads) {
    Style $list.Range("A$($head):G$head") @{ bold = $true; size = 13; fill = (Rgb 221 232 224); color = $ink; height = 22; down = 'Center' }
    if ($head -gt 2) { [void] $list.HPageBreaks.Add($list.Range("A$head")) }
}
[void] $list.Activate()
$book.Application.ActiveWindow.SplitRow = 1
$book.Application.ActiveWindow.FreezePanes = $true
Page $list @{ margins = 1.6, 2, 1.4, 1.8, 0.9, 0.8; rows = '$1:$1'; fit = 1, 0; LeftHeader = '&"Calibri,Bold"Lindenhof Garden Supply'; RightHeader = 'Price list 2027'; LeftFooter = 'Prices in EUR without VAT, valid from 1 January 2027'; RightFooter = 'Page &P of &N' }

[void] $cover.Activate()
Style $cover.Cells @{ font = 'Georgia'; size = 12 }
Widths $cover A 10, 52, 14
Picture $cover (Join-Path $pictures 'logo.png') 'A2' 330 110
Put $cover 'A11' @(@('Price list 2027'), @('for dealers and gardening clubs'))
Style $cover.Range('A11') @{ size = 34; bold = $true; color = $ink }
Style $cover.Range('A12') @{ size = 16; italic = $true; color = $green }
$rows = @(, @('Group', 'Contents', 'Articles'))
for ($at = 0; $at -lt $groups.Count; $at++) {
    $to = $at + 1 -lt $groups.Count ? $heads[$at + 1] - 1 : $last
    $rows += , @($groups[$at][0], $groups[$at][1], "=COUNTA('Price list'!B$($heads[$at] + 1):B$to)")
}
$rows += , @('', 'All articles', '=SUM(C16:C39)')
Put $cover 'A15' $rows
Style $cover.Range('A15:C15') @{ bold = $true; color = $green }
Border $cover.Range('A15:C15') 'Bottom' 'Medium' $green
Border $cover.Range('A16:C39') 'InsideH' 'Hair' (Rgb 170 180 174)
Style $cover.Range('A40:C40') @{ bold = $true }
Border $cover.Range('A40:C40') 'Top' 'Thin' $green
Style $cover.Range('C15:C40') @{ across = 'Right' }
Put $cover 'A42' @(, @('Orders under 80 EUR: 6.50 EUR for packing. Delivery free of charge from 350 EUR. Errors and changes reserved. Prices for quantities apply per article and order, not per year.'))
Style $cover.Range('A42:C42') @{ merge = $true; wrap = $true; size = 9; height = 40; down = 'Top' }
Page $cover @{ margins = 2.2, 2, 2, 2, 0.8, 0.8; centered = $true; fit = 1, 1 }
