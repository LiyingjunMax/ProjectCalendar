"""Reproduce the two bundled workbooks with Codex's local spreadsheet runtime.

Run with the bundled Python. Override CODEX_SPREADSHEET_TOOLS if the installed
skill's container_tools directory lives outside CODEX_HOME.
"""

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from zipfile import ZipFile

from lxml import etree


HERE = Path(__file__).resolve().parent
NODE = Path(sys.executable).resolve().parents[1] / 'node'
CODEX_HOME = Path(os.environ.get('CODEX_HOME') or Path.home() / '.codex')
SKILLS = CODEX_HOME / 'plugins/cache/openai-primary-runtime'
WORKBOOKS = {
    '团队排期.xlsx': [('版本排期', 'G', 'I', 10), ('休假调班', 'D', 'F', 9),
                      ('自定义节点', 'G', 'I', 14)],
    '个人节点.xlsx': [('其他节点', 'F', 'H', 13)],
}


def tool_path():
    if 'CODEX_SPREADSHEET_TOOLS' in os.environ:
        return Path(os.environ['CODEX_SPREADSHEET_TOOLS'])
    return max(SKILLS.glob('spreadsheets/*/skills/spreadsheets/container_tools'),
               key=lambda directory: directory.stat().st_mtime)


def build(folder):
    node = NODE / 'bin/node.exe'
    tools = tool_path()
    shutil.copyfile(HERE / 'workbook.mjs', folder / 'workbook.mjs')
    modules = folder / 'node_modules'
    subprocess.run([node, '-e', "require('fs').symlinkSync(process.argv[1], process.argv[2], 'junction')",
                    NODE / 'node_modules', modules], check=True)
    try:
        subprocess.run([node, 'workbook.mjs'], cwd=folder, check=True)
    finally:
        # Remove only this temporary NTFS junction, never the dependency tree.
        modules.rmdir()

    add_version_choices(folder)
    for filename, sheets in WORKBOOKS.items():
        check_workbook(folder, tools, filename, sheets)
    for filename in WORKBOOKS:
        shutil.copyfile(folder / filename, HERE / filename)


def add_version_choices(folder):
    """Bind the dropdown to a hidden local list without rewriting sheet styles."""
    path = folder / '个人节点.xlsx'
    temp = path.with_suffix('.tmp')
    ns = '{http://schemas.openxmlformats.org/spreadsheetml/2006/main}'
    with ZipFile(path) as original, ZipFile(temp, 'w') as updated:
        for part in original.infolist():
            data = original.read(part)
            if part.filename == 'xl/workbook.xml':
                root = etree.fromstring(data)
                sheets = root.find(ns + 'sheets')
                sheets.find(ns + "sheet[@name='日历版本列表']").set('state', 'hidden')
                names = root.find(ns + 'definedNames')
                if names is None:
                    names = etree.Element(ns + 'definedNames')
                    sheets.addnext(names)
                name = etree.SubElement(names, ns + 'definedName', name='ProjectCalendarVersions')
                name.text = "'日历版本列表'!$A$1:$A$1"
                data = etree.tostring(root, encoding='utf-8', xml_declaration=True)
            updated.writestr(part, data)
    temp.replace(path)


def check_workbook(folder, tools, filename, sheets):
    def check(script, *parameters):
        # The formatter tries to copy POSIX permissions. Windows creates this
        # disposable file with the same inherited ACL and has no os.fchmod.
        wrapper = []
        if script == 'set_default_font.py' and os.name == 'nt' and not hasattr(os, 'fchmod'):
            wrapper = ['-c', 'import os, sys, runpy; os.fchmod=lambda fd,mode: None; '
                       'sys.argv.pop(0); sys.path.insert(0,os.path.dirname(sys.argv[0])); '
                       'runpy.run_path(sys.argv[0], run_name="__main__")']
        subprocess.run([sys.executable, '-B', '-X', 'utf8', *wrapper, tools / script, filename, *parameters],
                       cwd=folder, check=True)

    common = ['--middle', '--font', 'Microsoft YaHei']
    # Normalize this Windows Excel host's actual 7-pixel padding and 9-pixel
    # digits to the checker's fixed five-pixel padding model.
    style = ['--gutter-digit-px', str(round(9 * 5 / 7))]
    for name, last, hints, end in sheets:
        common.extend(['--print-input', name])
        style.extend(['--title', f'{name}!B2:{hints}2', '--gutter', f'{name}!A',
                      '--neutral-header', f'{name}!B5:{last}5',
                      '--authored-prose', f'{name}!{hints}5:{hints}{end}'])
    check('set_default_font.py', *common)
    check('check_style.py', *common, *style)
    check('check_formulas.py')
    check('check_worksheet_order.py')


if __name__ == '__main__':
    with tempfile.TemporaryDirectory(prefix='project-calendar-sheet-') as temp:
        build(Path(temp))
