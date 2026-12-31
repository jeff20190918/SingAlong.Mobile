"""Apply reviewed music interface terms after generating translations."""
import json
import pathlib
import re
from opencc import OpenCC

path = pathlib.Path('Resources/Raw/translations.json')
data = json.loads(path.read_text(encoding='utf-8'))
codes = ['zh-CN','en','ja','ko','ru','es','fr','de','it','pt-BR']
convert = OpenCC('t2s')
for language in codes:
    values = data.setdefault(language, {})
    if language == 'zh-CN':
        for key in values:
            values[key] = convert.convert(key)
for line in pathlib.Path('scripts/ui_terms.tsv').read_text(encoding='utf-8').splitlines():
    fields = line.split('\t')
    if len(fields) != 11:
        raise ValueError(fields[0])
    for language, value in zip(codes, fields[1:]):
        data.setdefault(language, {})[fields[0]] = value
for language in codes:
    values = data[language]
    for key in list(values):
        if key.startswith('✓ ') and key[2:] in values:
            values[key] = '✓ ' + values[key[2:]]
        source_fields = re.findall(r'\{\d+(?::[^}]+)?\}', key)
        if sorted(source_fields) != sorted(re.findall(r'\{\d+(?::[^}]+)?\}', values[key])):
            values[key] = key
path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')
