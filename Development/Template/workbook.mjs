// Invoked by build.py in a temporary directory with the bundled artifact tool.
import fs from 'node:fs/promises'
import { SpreadsheetFile, Workbook } from '@oai/artifact-tool'

const font = 'Microsoft YaHei'
const ink = '#233B50'
const blue = '#336B87'
const field = '#FFF7DB'
const optional = '#FFFCF1'
const sampleVersion = '示例 1.0'
const issue = {fill:'#FCE5DE',font:{bold:true,color:'#A83422'}}
const dateColors = {
  '橙色':'#FFE3C1', '蓝色':'#D7E9FF', '青色':'#CCF1F1', '红色':'#FFD9D7',
  '紫色':'#E9DDFD', '绿色':'#D9F2D7', '粉色':'#FBD9E9', '黄色':'#FFEDAA',
  '无底色':'#FFFFFF',
}
// Native Excel 1900-date serials. Some Windows clients display ISO 'd' cells as text.
const excelDate = iso => (Date.parse(iso)-Date.UTC(1899,11,30))/86400000
const versions = {
  name:'版本排期', title:'项目版本计划', last:'G', note:'I', count:200,
  headers:['版本名称','开始日期','美术截止','切分支','开灰度','正式上线'],
  widths:[18,14,14,14,14,14], required:['B','C','G'], dates:'C:G',
  hints:['每行一个版本，名称须唯一。','请填版本名称、开始日期和正式上线日期。','美术截止、切分支、开灰度可稍后补填。',
         '日历自动计算版本周期和可用工作日。','工期包含开始日，不含正式上线当天。'],
}
const sameDayHint = '同一天有多个节点时，每个节点填一行。'
const colorHints = [
  '只想标记某一天，只填日期和日期底色即可。','底色留空时，日历自动配色。',
  '选择“无底色”可取消当天的底色。','也可输入六位色值，例如 #2D79E6。',
]
const nodes = {
  isNodeSheet:true,
  name:'其他节点', title:'日常工作节点', last:'F', remarks:'E', note:'H', count:1000,
  headers:['日期','节点名称','所属版本','备注','日期底色'],
  widths:[18,36,19,27,14], required:['B','C'], dates:'B:B',
  hints:['记录节点时，填写日期和节点名称。', sameDayHint,
         '所属版本可留空，或下拉选择团队版本。','填了版本或备注，点待办行末叹号即可查看。', ...colorHints],
}
const teamNodes = {
  ...nodes,
  name:'自定义节点', title:'团队共享节点', last:'G', remarks:'F', note:'I',
  headers:['日期','节点名称','所属版本','负责人','备注','日期底色'],
  widths:[18,23,17,13,24,14],
  hints:['填写日期和节点名称，例如“团建日”。','这里只记录团队活动，不改变上下班安排。',
         '团队活动不会加入个人待办。', sameDayHint, '所属版本选填，名称须与团队排期一致。',
         ...colorHints],
}
const shifts = {
  name:'休假调班', title:'公司出勤调整', last:'D', note:'F', count:500,
  headers:['日期','类型','名称'], widths:[18,14,32], required:['B','C'], dates:'B:B',
  hints:['只填公司特殊安排，每个日期填一次。','例如，周六补班时，选择“上班”。','这里的设置优先于法定假期和周末。','日历已预置 2026 年和 2027 年的调休安排。'],
}

function validate(sheet, address, rule, message) {
  sheet.getRange(address).dataValidation = {
    allowBlank:true, rule,
    errorAlert:{style:'stop',title:'请检查输入',message},
  }
}
function addSheet(book, spec) {
  const sheet = book.worksheets.add(spec.name)
  const {last, count, note} = spec
  const end = count+5
  const cells = a=>sheet.getRange(a)
  sheet.showGridLines = false
  sheet.freezePanes.freezeRows(5)
  const main = cells('B5:'+last+end)
  main.format.font = { name:font, size:10, color:ink }
  main.format.verticalAlignment = 'center'
  main.format.rowHeight = 14
  cells('B6:'+last+end).format.fill = optional
  cells('B6:'+last+end).format.horizontalAlignment = 'left'
  for (const col of spec.required) {
    const range=cells(col+'6:'+col+end)
    range.format.fill=field
    const missing = spec.isNodeSheet && col==='C'
      ? `AND(C6="",OR(COUNTA(D6:${spec.remarks}6)>0,AND(B6<>"",${last}6="")))`
      : 'AND(COUNTA($B6:$'+last+'6)>0,'+col+'6="")'
    range.conditionalFormats.addCustom(missing,issue)
  }
  // Calibrated by setting ColumnWidth=2.00 via Windows Excel and reading its saved width.
  cells('A1').format.columnWidth = 2.77777777777778
  spec.widths.forEach((width,i)=>{sheet.getCell(4,i+1).format.columnWidth=width})
  sheet.getCell(4,spec.widths.length+1).format.columnWidth=2.5
  cells(note+'5').format.columnWidth=42

  const heading = cells('B2:'+note+'2')
  heading.format.font={ name:font, size:14, bold:true, color:ink }
  heading.format.verticalAlignment='center'
  heading.format.rowHeight=24
  heading.format.borders={bottom:{style:'thin',color:'#AACAD5'}}
  cells('B2').values=[[spec.title]]
  cells('B3').values=[[spec.name]]
  cells('B3').format.font={ name:font, size:10, color:blue }
  cells('B3').format.verticalAlignment='center'
  cells('B4').format.rowHeight=7
  const headers=cells('B5:'+last+'5')
  headers.values=[spec.headers]
  headers.format.font={ name:font, size:10, bold:true, color:ink }
  headers.format.fill='#F2F2F2'
  headers.format.horizontalAlignment='center'
  const tips=cells(note+'5:'+note+(5+spec.hints.length))
  tips.values=[['填写提示'], ...spec.hints.map(s=>[s])]
  tips.format.font={ name:font, size:10, color:'#476377' }
  tips.format.verticalAlignment='center'
  tips.format.horizontalAlignment='left'
  cells(note+'5').format.font={ name:font, size:10, bold:true, color:blue }
  const [firstDate,lastDate]=spec.dates.split(':')
  const address=firstDate+'6:'+lastDate+end
  cells(address).setNumberFormat('yyyy-mm-dd')
  cells(address).format.horizontalAlignment='right'
  validate(sheet,address,{type:'date',operator:'between',formula1:1,formula2:2958465},'请输入完整日期，例如 2027-01-22。')
  if (spec===versions) {
    cells('B6:B'+end).setNumberFormat('@')
    cells('B6:B'+end).conditionalFormats.addCustom('AND(B6<>"",SUMPRODUCT(--EXACT($B$6:$B$'+end+',B6))>1)',issue)
    cells('G6:G'+end).conditionalFormats.addCustom('AND(C6<>"",G6<>"",G6<C6)',issue)
    cells('B6:G6').values=[[sampleVersion,excelDate('2026-12-11'),excelDate('2027-01-08'),
      excelDate('2027-01-13'),excelDate('2027-01-18'),excelDate('2027-01-22')]]
  } else if (spec.isNodeSheet) {
    cells('D6:D'+end).setNumberFormat('@')
    if (spec===nodes) {
      cells('D6:D'+end).dataValidation={allowBlank:true,rule:{type:'list',formula1:'ProjectCalendarVersions'}}
    }
    const colorColumn=cells(last+'6:'+last+end)
    colorColumn.setNumberFormat('@')
    colorColumn.format.horizontalAlignment='center'
    // The app also accepts #RRGGBB. Keep the dropdown advisory, not blocking.
    colorColumn.dataValidation={allowBlank:true,rule:{type:'list',values:Object.keys(dateColors)}}
    for(const [label,fill] of Object.entries(dateColors)) {
      colorColumn.conditionalFormats.addCustom(last+'6="'+label+'"',{fill})
    }
  } else {
    validate(sheet,'C6:C'+end,{type:'list',values:['上班','休息']},'请选择上班或休息。')
    cells('B6:B'+end).conditionalFormats.addCustom('AND(B6<>"",COUNTIF($B$6:$B$'+end+',B6)>1)',issue)
  }
  const body = cells('B6:'+last+end)
  body.format.borders={insideVertical:{style:'thin',color:'#FFFFFF'}}
  body.conditionalFormats.addCustom('MOD(ROW(),2)=1',{fill:'#FFFEFA'})
}

async function writeWorkbook(filename, specs) {
  const book = Workbook.create()
  for (const spec of specs) addSheet(book, spec)
  if (specs.includes(nodes)) {
    const sample = book.worksheets.add('日历版本列表').getRange('A1')
    sample.values = [[sampleVersion]]
    sample.format.font = {name:font, size:10, color:ink}
    sample.setNumberFormat('@')
  }
  book.recalculate()
  for (const spec of specs) {
    const data=await book.inspect({kind:'table', range:spec.name+'!B5:'+spec.last+'7', include:'values,formulas',
                                  tableMaxRows:3,tableMaxCols:8})
    console.log(data.ndjson)
    const lastRow=Math.max(13,6+spec.hints.length)
    const img=await book.render({sheetName:spec.name,range:'A1:'+spec.note+lastRow,scale:1.2,format:'png'})
    await fs.writeFile(spec.name+'.png',new Uint8Array(await img.arrayBuffer()))
  }
  const errors=await book.inspect({kind:'match',searchTerm:'#REF!|#DIV/0!|#VALUE!|#NAME\\?|#N/A|#NUM!|#NULL!|#SPILL!|#CALC!',
                                  options:{useRegex:true,maxResults:10}})
  console.log(errors.ndjson)
  const output=await SpreadsheetFile.exportXlsx(book)
  await output.save(filename)
}

await writeWorkbook('团队排期.xlsx', [versions, shifts, teamNodes])
await writeWorkbook('个人节点.xlsx', [nodes])
