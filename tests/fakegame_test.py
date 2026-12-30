"""Starts the fake game with the real proxy, core and adapter in temporary folders.

Usage: python -I tests/fakegame_test.py [text ...]     only tests whose name contains one of the texts
Needs the files of build-release.ps1 in build/bin and build/tests. No window, nothing outside build/tests.

ESL_TEST_SHROUDTOPIA_MODS: optional folder with published 1.0.0 mods (<id>/<id>.dll) for the adapter
probe. They are copied. Without it that test is reported as skipped.
"""
import contextlib
import ctypes
import hashlib
import json
import msvcrt
import os
import random
import re
import shutil
import statistics
import subprocess
import sys
import threading
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BIN = os.path.join(ROOT, 'build', 'bin')
TESTS = os.path.join(ROOT, 'build', 'tests')
RUN = os.path.join(TESTS, 'run')
SCHEMAS = os.path.join(ROOT, 'tests', 'fixtures', 'contracts', 'schemas')
with open(os.path.join(ROOT, 'version.txt'), encoding='ascii') as version_file:
    VERSION = version_file.read().strip()
WINDOWS = os.environ['SystemRoot']
NO_WINDOW = 0x08000000
KILLED = 0xDEAD
GAME_CRASH = 0x2A                       # the crash handler of the game ends with ExitProcess of this code
CRASHES = GAME_CRASH, 0x29, 0x17, 0xC0000005, 0xC0000409
CONTROL_C = 0xC000013A                  # Windows ends a console program with it
CODE = 37                               # exit code of the fake game; must arrive unchanged

kernel32 = ctypes.WinDLL('kernel32', use_last_error=True)
kernel32.SetErrorMode(0x8007)           # inherited: a crash in a test never opens a dialog
kernel32.CreateFileW.restype = ctypes.c_void_p
kernel32.CreateFileW.argtypes = [ctypes.c_wchar_p, ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p,
                                 ctypes.c_uint32, ctypes.c_uint32, ctypes.c_void_p]
kernel32.CloseHandle.argtypes = [ctypes.c_void_p]


# --- JSON schema, the subset that the contract uses ---

def schema(name):
    with open(os.path.join(SCHEMAS, name + '.schema.json'), encoding='utf-8') as file:
        return json.load(file)


def validate(rule, value, path='$'):
    types = {'object': dict, 'array': list, 'string': str, 'boolean': bool, 'integer': int, 'number': (int, float)}
    kind = rule.get('type')
    if kind and (not isinstance(value, types[kind]) or (kind in ('integer', 'number') and isinstance(value, bool))):
        return ['%s: not %s' % (path, kind)]
    errors = []
    if 'enum' in rule and value not in rule['enum']:
        errors.append('%s: %r not allowed' % (path, value))
    if 'const' in rule and value != rule['const']:
        errors.append('%s: not %r' % (path, rule['const']))
    if 'pattern' in rule and not re.search(rule['pattern'], value):
        errors.append('%s: %r does not fit the pattern' % (path, value))
    if len(value) < rule.get('minLength', 0) if kind == 'string' else False:
        errors.append(path + ': too short')
    if len(value) > rule.get('maxLength', 1 << 30) if kind == 'string' else False:
        errors.append(path + ': too long')
    if 'minimum' in rule and value < rule['minimum'] or 'maximum' in rule and value > rule['maximum']:
        errors.append(path + ': out of range')
    if kind == 'object':
        errors += ['%s.%s: missing' % (path, key) for key in rule.get('required', []) if key not in value]
        for key, item in value.items():
            if 'propertyNames' in rule and validate(rule['propertyNames'], key):
                errors.append('%s.%s: key' % (path, key))
            sub = rule.get('properties', {}).get(key, rule.get('additionalProperties'))
            if isinstance(sub, dict):
                errors += validate(sub, item, path + '.' + key)
    if kind == 'array':
        if not rule.get('minItems', 0) <= len(value) <= rule.get('maxItems', 1 << 30):
            errors.append(path + ': count')
        for index, item in enumerate(value):
            errors += validate(rule['items'], item, '%s[%d]' % (path, index))
    return errors


# --- One installation in a temporary folder ---

def sha256(path):
    with open(path, 'rb') as file:
        return hashlib.sha256(file.read()).hexdigest()


def read_shared(path):
    """Like open().read(), but never in the way of a writer that replaces the file."""
    handle = kernel32.CreateFileW(path, 0x80000000, 7, None, 3, 0, None)
    if handle in (None, ctypes.c_void_p(-1).value):
        return None
    with os.fdopen(msvcrt.open_osfhandle(handle, os.O_RDONLY), 'rb') as file:
        return file.read()


class Result:
    """What one start of the fake game left behind."""

    def __init__(self, game, code, statuses, sessions):
        self.code = code
        self.statuses = statuses        # every status.json that was seen, in order
        self.sessions = sessions
        self.events = []
        text = game.read('fakegame.log') or ''
        for line in text.splitlines():
            ms, thread, lock, what = line.split(' ', 3)
            self.events.append((int(ms), int(thread), int(lock), what))

    @property
    def status(self):
        return self.statuses[-1] if self.statuses else None

    def names(self):
        return [event[3] for event in self.events]

    def find(self, start):
        return [event for event in self.events if event[3].startswith(start)]

    def first(self, start):
        found = self.find(start)
        assert found, 'no event "%s" in %s' % (start, self.names())
        return found[0]

    def states(self):
        return {mod['id']: mod['state'] for mod in self.status['mods']}

    def mod(self, name):
        return next(mod for mod in self.status['mods'] if mod['id'] == name)


class Game:
    def __init__(self, name, side='client', loader=True):
        self.dir = os.path.join(RUN, name)
        self.side = side
        self.exe = 'enshrouded_server.exe' if side == 'server' else 'enshrouded.exe'
        os.makedirs(self.dir)
        shutil.copy(os.path.join(TESTS, 'fakegame.exe'), self.path(self.exe))
        shutil.copy(os.path.join(BIN, 'dinput8.dll'), self.dir)
        if loader:
            os.makedirs(self.path('esl/loader'))
            for file in 'esl_core.dll', 'esl_shroudtopia.dll':
                shutil.copy(os.path.join(BIN, file), self.path('esl/loader'))
            shutil.copy(os.path.join(ROOT, 'loader', 'foreign.json'), self.path('esl/loader'))

    def path(self, name):
        return os.path.join(self.dir, *name.split('/'))

    def write(self, name, content):
        path = self.path(name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        if not isinstance(content, (str, bytes)):
            content = json.dumps(content)
        with open(path, 'wb') as file:
            file.write(content.encode('utf-8') if isinstance(content, str) else content)

    def read(self, name):
        data = read_shared(self.path(name))
        return None if data is None else data.decode('utf-8')

    def json(self, name):
        text = self.read(name)
        return None if text is None else json.loads(text)

    def add_mod(self, name, dll='testmod.dll', **changes):
        os.makedirs(self.path('esl/mods/' + name), exist_ok=True)
        entry = self.path('esl/mods/%s/%s.dll' % (name, name))
        shutil.copy(dll if os.path.isabs(dll) else os.path.join(TESTS, dll), entry)
        manifest = {
            'schema': 1, 'id': name, 'name': name, 'version': '1.0.0', 'sides': ['client', 'server'],
            'entry': {'type': 'esl-c', 'file': name + '.dll'}, 'abi': 1, 'loader': '>=0.9.0 <2.0.0',
            'game': {'tested': ['27410447'], 'policy': 'warn'}, 'requires': [], 'optional': [], 'conflicts': [], 'groups': [],
            'replaces': [], 'counterpart': {'required': False, 'note': {'de': 'x'}}, 'files': {name + '.dll': sha256(entry)}}
        manifest.update(changes)
        errors = validate(schema('esl.mod'), manifest)
        assert not errors, errors
        self.write('esl/mods/%s/esl.mod.json' % name, manifest)
        return self

    def profile(self, *mods):
        self.write('esl/profiles/test.json', {'schema': 1, 'id': 'test', 'name': 'Test', 'side': self.side,
                                              'mods': {mod: {'enabled': True} for mod in mods}})
        return self.mode()

    def mode(self, **changes):
        self.write('esl/state/mode.json', {'schema': 1, 'mode': 'profile', 'profile': 'test', 'changedAt': '2026-12-24T12:00:00Z',
                                           'changedBy': 'launcher', 'logLevel': 'info', **changes})
        return self

    def snapshot(self, *mods):
        lines = ''.join('%s 1.0.0 %s\n' % (mod, sha256(self.path('esl/mods/%s/%s.dll' % (mod, mod)))) for mod in sorted(mods))
        return hashlib.sha256(lines.encode()).hexdigest()[:16]

    def last_good(self, *mods):
        self.write('esl/state/last_good.json', {
            'schema': 1, 'profile': 'test', 'snapshot': self.snapshot(*mods), 'gameBuild': 'unknown', 'at': '2026-12-24T12:00:00Z',
            'mods': [{'id': mod, 'version': '1.0.0', 'sha256': sha256(self.path('esl/mods/%s/%s.dll' % (mod, mod)))} for mod in mods]})
        return self

    def marker(self, stage, mod='', snapshot='', **changes):
        """The session.json of an earlier start."""
        self.write('esl/state/session.json', {'schema': 1, 'pid': 4, 'processCreated': '1', 'profile': 'test', 'snapshot': snapshot,
                                              'stage': stage, 'currentMod': mod, 'ended': '', **changes})
        return self

    def start(self, *arguments, popen=None, **options):
        log = self.path('fakegame.log')
        if os.path.exists(log):
            os.remove(log)
        environment = {key: value for key, value in os.environ.items() if not key.startswith('FAKE_')}
        environment.update({'FAKE_' + key: value for key, value in options.items()})
        quiet = {'creationflags': NO_WINDOW, 'stdin': subprocess.DEVNULL, 'stdout': subprocess.DEVNULL, 'stderr': subprocess.DEVNULL}
        return subprocess.Popen([self.path(self.exe), '--exit', str(CODE)] + [str(argument) for argument in arguments],
                                cwd=self.dir, env=environment, **{**quiet, **(popen or {})})

    def watch(self, process, limit=30):
        """Reads status.json and session.json until the process ends. Each version must fit its schema."""
        rules = {'status': schema('status'), 'session': schema('session')}
        seen = {'status': [], 'session': []}
        old = {name: read_shared(self.path('esl/state/%s.json' % name)) for name in rules} if process.poll() is None else {}
        end = time.time() + limit
        running = True
        while running:
            running = process.poll() is None
            if time.time() > end:
                process.kill()
                raise AssertionError('the fake game hangs')
            for name, rule in rules.items():
                data = read_shared(self.path('esl/state/%s.json' % name))
                if data is None or data == old.get(name):
                    continue
                try:
                    value = json.loads(data.decode('utf-8'))
                except ValueError:
                    # The last write of session.json is in place (CONTRACTS.md 4.3): read again.
                    assert name == 'session', data
                    time.sleep(0.05)
                    value = json.loads(self.read('esl/state/session.json'))
                old[name] = data
                errors = validate(rule, value)
                assert not errors, '%s.json: %s' % (name, errors)
                if value['pid'] == process.pid:
                    seen[name].append(value)
            time.sleep(0.002)
        return Result(self, process.returncode, seen['status'], seen['session'])

    def run(self, *arguments, code=CODE, **options):
        result = self.watch(self.start(*arguments, **options))
        assert result.code == code, 'exit code %d instead of %d, %s' % (result.code, code, result.names())
        return result

    def log(self, side=None):
        return self.read('esl/logs/esl-%s.log' % (side or self.side))


def two_mods(name, **options):
    return Game(name, **options).add_mod('alpha').add_mod('beta').profile('alpha', 'beta')


def signed(code):
    """The fake game reads its exit code as an int."""
    return code - (1 << 32) if code >> 31 else code


def is_loaded_normally(result):
    """The game itself: all its steps, DirectInput works."""
    names = result.names()
    for step in 'exe static constructor', 'exe main', 'exe loads winmm', 'exe end':
        assert step in names, (step, names)
    caps = result.first('dinput')[3]
    assert 'create=0x00000000 device=0x00000000 caps=0x00000000' in caps and not caps.endswith('keys=0'), caps


SHORT = ('--winmm', 20, '--run', 700)
# For tests that failed on a busy PC: there, at idle priority, the mods need more than a second to start.
PATIENT = ('--winmm', 20, '--run', 3000)


# --- 1. The game always starts ---

def test_start_without_esl_folder():
    is_loaded_normally(Game('no-esl', loader=False).run('--dinput', '--run', 300))


def test_start_with_broken_core():
    with open(os.path.join(BIN, 'esl_core.dll'), 'rb') as file:
        core = file.read()
    with open(os.path.join(WINDOWS, 'SysWOW64', 'version.dll'), 'rb') as file:
        x86 = file.read()
    with open(os.path.join(WINDOWS, 'System32', 'version.dll'), 'rb') as file:
        other = file.read()
    zeros = core[:len(core) // 2] + bytes(len(core) - len(core) // 2)
    cores = {'missing': None, 'empty': b'', 'cut-100': core[:100], 'cut-half': core[:len(core) // 2], 'cut-4k': core[:4096],
             'half-zero': zeros, 'x86': x86, 'other-dll': other, 'text': b'MZ not a dll'}
    for name, data in cores.items():
        game = two_mods('core-' + name)
        os.remove(game.path('esl/loader/esl_core.dll'))
        if data is not None:
            game.write('esl/loader/esl_core.dll', data)
        result = game.run('--dinput', '--run', 200)
        is_loaded_normally(result)
        assert not result.find('alpha'), name


def test_start_with_damaged_files():
    for name, text in {'no-mode': None, 'bad-mode': '{ "schema": 1, "mode": ', 'mode-2': '{"schema": 2, "mode": "profile", "profile": "test"}',
                       'mode-list': '[]', 'mode-empty': ''}.items():
        game = two_mods(name)
        os.remove(game.path('esl/state/mode.json'))
        if text is not None:
            game.write('esl/state/mode.json', text)
        result = game.run('--dinput', '--run', 200)
        is_loaded_normally(result)
        assert result.status['mode'] == 'off' and result.status['mods'] == [], result.status
        assert bool(result.status['fallbackReason']) == (text is not None), result.status
    game = two_mods('no-profile')
    os.remove(game.path('esl/profiles/test.json'))
    result = game.run('--dinput', '--run', 200)
    is_loaded_normally(result)
    assert result.status['mode'] == 'safe' and 'Profil' in result.status['fallbackReason']
    game = two_mods('no-foreign')
    game.write('esl/loader/foreign.json', '{')
    assert game.run(*SHORT).states() == {'alpha': 'active', 'beta': 'active'}


def test_start_with_blocked_folders():
    game = Game('esl-is-a-file', loader=False)
    game.write('esl', 'x')
    is_loaded_normally(game.run('--dinput', '--run', 200))
    game = Game('state-is-a-file').add_mod('alpha')
    game.write('esl/state', 'x')
    is_loaded_normally(game.run('--dinput', '--run', 200))
    # The marker cannot be written: no protection, so no mods.
    game = two_mods('marker-is-a-folder')
    os.makedirs(game.path('esl/state/session.json'))
    process = game.start('--dinput', '--run', 300)
    assert process.wait(20) == CODE
    status = game.json('esl/state/status.json')
    assert status['mode'] == 'safe' and status['fallbackReason'], status


def test_wrong_architecture_mod():
    game = two_mods('x86-mod')
    shutil.copy(os.path.join(WINDOWS, 'SysWOW64', 'version.dll'), game.path('esl/mods/alpha/alpha.dll'))
    manifest = game.json('esl/mods/alpha/esl.mod.json')
    manifest['files']['alpha.dll'] = sha256(game.path('esl/mods/alpha/alpha.dll'))
    game.write('esl/mods/alpha/esl.mod.json', manifest)
    result = game.run('--dinput', *SHORT)
    is_loaded_normally(result)
    assert result.states() == {'alpha': 'bad_file', 'beta': 'active'}


def test_other_exe():
    game = two_mods('other-exe')
    os.rename(game.path('enshrouded.exe'), game.path('setup.exe'))
    game.exe = 'setup.exe'
    result = game.run('--dinput', '--run', 200)
    is_loaded_normally(result)
    assert result.status is None and not os.path.exists(game.path('esl/logs'))


def test_missing_mod_is_named():
    """Switched on, but not installed: one line for it, none for a mod that is off or only damaged."""
    game = Game('missing-mod').add_mod('alpha').add_mod('beta').add_mod('gamma').profile('alpha', 'beta', 'zeta')
    os.remove(game.path('esl/mods/beta/esl.mod.json'))
    profile = game.json('esl/profiles/test.json')
    profile['mods']['delta'] = {'enabled': False}
    game.write('esl/profiles/test.json', profile)
    assert game.run(*SHORT).states() == {'alpha': 'active', 'beta': 'bad_manifest', 'gamma': 'disabled'}
    lines = [line for line in game.log().splitlines() if 'not installed' in line]
    assert len(lines) == 1 and ' WARN  [loader] ' in lines[0] and '"zeta"' in lines[0], game.log()


def test_locked_mode_file():
    """A virus scanner holds mode.json without sharing, for a moment or for the whole start."""
    for name, held, mode in ('short', 0.03, 'profile'), ('long', 30, 'off'):
        game = two_mods('locked-mode-' + name)
        handle = kernel32.CreateFileW(game.path('esl/state/mode.json'), 0x80000000, 0, None, 3, 0, None)
        release = threading.Timer(held, kernel32.CloseHandle, [handle])
        process = game.start('--winmm', 20, '--run', 900)
        # The core starts some 10 ms after the process. Counting from its log makes the time exact.
        while not os.path.exists(game.path('esl/logs/esl-client.log')):
            time.sleep(0.001)
        release.start()
        result = game.watch(process)
        if release.is_alive():
            release.cancel()
            kernel32.CloseHandle(handle)
        assert result.code == CODE and result.status['mode'] == mode, result.status
        assert 'besch' not in result.status['fallbackReason'], result.status
        assert bool(result.status['fallbackReason']) == (mode == 'off'), result.status


def test_guides_name_the_packages():
    """The other package of each mod is for Shroudtopia. With it nothing of the guides would work."""
    client = {'Enshrouded-Minimap-Plus-v2.0.0-esl.zip', 'Enshrouded-Loot-Magnet-v2.1.0-esl.zip'}
    server = {'Enshrouded-Loot-Magnet-Server-v2.1.0-esl.zip'}
    for path, names in (('README.md', client | server), ('README.de.md', client | server), ('loader/ANLEITUNG-launcher.txt', client | server),
                        ('loader/ANLEITUNG-client.txt', client), ('loader/ANLEITUNG-server.txt', server)):
        with open(os.path.join(ROOT, path), encoding='utf-8') as file:
            found = set(re.findall(r'Enshrouded-[\w.-]+-esl\.zip', file.read()))
        assert found == names, (path, found)


def test_locked_quarantine_file():
    """Nobody knows then which mod must not run: none of them is loaded, and the entry stays."""
    game = two_mods('locked-quarantine').marker('start', 'alpha')
    assert game.run(*SHORT).states()['alpha'] == 'quarantined'
    before = game.read('esl/state/quarantine.json')
    handle = kernel32.CreateFileW(game.path('esl/state/quarantine.json'), 0x80000000, 0, None, 3, 0, None)
    result = game.run(*SHORT)
    kernel32.CloseHandle(handle)
    assert result.status['mode'] == 'safe' and 'quarantine.json' in result.status['fallbackReason'], result.status
    assert not result.find('alpha') and not result.find('beta') and game.read('esl/state/quarantine.json') == before
    assert game.run(*SHORT).states() == {'alpha': 'quarantined', 'beta': 'active'}


def test_mode_file():
    """The launcher reads the same cases (DocumentTests.cs)."""
    with open(os.path.join(ROOT, 'tests', 'fixtures', 'mode.json'), encoding='utf-8') as file:
        cases = json.load(file)
    game = two_mods('mode-file')
    for case in cases:
        game.write('esl/state/mode.json', case['text'])
        result = game.run('--run', 0)
        assert result.status['mode'] == ('profile' if case['on'] else 'off'), (case['name'], result.status)


def test_words_on_the_server():
    """The reader has no game, only a server. This side is checked with all reasons that can name it."""
    game = Game('server-words', side='server').add_mod('alpha').add_mod('beta').add_mod('gamma').add_mod('zeta')
    game.add_mod('omega', game={'tested': ['1'], 'policy': 'block'}).profile('alpha', 'beta', 'gamma', 'omega', 'zeta').marker('start', 'zeta')
    shutil.copy(os.path.join(TESTS, 'chain_testmod.dll'), game.path('alpha.dll'))
    game.write('dinput8-chain.ini', '[Chain]\nalpha.dll\n')
    result = game.run(*SHORT, beta='start=3', gamma='av_start')
    assert result.states() == {'alpha': 'conflict', 'beta': 'conflict', 'gamma': 'failed', 'omega': 'missing_dep', 'zeta': 'quarantined'}, result.status
    texts = [mod['reason'] for mod in result.status['mods']]
    handle = kernel32.CreateFileW(game.path('esl/state/mode.json'), 0x80000000, 0, None, 3, 0, None)
    texts.append(game.run(*SHORT).status['fallbackReason'])
    kernel32.CloseHandle(handle)
    print('      ' + '\n      '.join(texts))
    assert all(texts) and not any('Spiel' in text for text in texts), texts
    assert 'den Server neu starten' in texts[-1] and all('Spiel' not in line for line in game.log().splitlines())


def test_huge_foreign_file():
    """950 KB with 95,000 keys, read on the main thread before the game starts."""
    game = two_mods('huge-file')
    game.write('shroudtopia.dll', b'MZ')
    game.write('winmm.dll', b'shroudtopia.dll')
    game.write('shroudtopia.json', '{' + ','.join('"%05x":0' % i for i in range(95000)) + '}')
    # This winmm.dll cannot be loaded, so the mods start after the full 3 s.
    assert game.run('--run', 3800).states() == {'alpha': 'active', 'beta': 'active'}
    decided = float(re.search(r'decided after ([0-9.]+) ms', game.log()).group(1))
    print('      decided after %.0f ms' % decided)
    assert decided < 1000, decided


# --- 2. Order, threads, times, status.json ---

def test_order_and_threads():
    for side in 'client', 'server':
        game = Game('order-' + side, side=side).add_mod('alpha', requires=[{'id': 'zeta'}]).add_mod('zeta').profile('alpha', 'zeta')
        result = game.run('--dinput', '--winmm', 400, '--run', 1500, alpha='tick_ms=100,start_takes=150')
        is_loaded_normally(result)
        steps = ['zeta attach', 'alpha attach', 'exe static constructor', 'exe main', 'exe loads winmm',
                 'zeta open', 'zeta start', 'alpha open', 'alpha start', 'alpha tick', 'exe end']
        positions = [result.events.index(result.first(step)) for step in steps]
        assert positions == sorted(positions), result.names()
        main = result.first('exe main')[1]
        assert result.first('zeta attach')[1] == main and result.first('alpha attach')[1] == main, 'loaded on the main thread'
        host = result.first('zeta open')[1]
        calls = [event for event in result.events if re.match('(alpha|zeta) (open|start|tick)', event[3])]
        assert host != main and {event[1] for event in calls} == {host}, 'one host thread for all calls'
        assert not any(event[2] for event in calls), 'never under the loader lock'
        opened = result.first('zeta open')[3]
        assert 'side=%d build=unknown loader=%s id=zeta folders=3 legacy=0' % (2 if side == 'server' else 1, VERSION) in opened, opened

        states = [{mod['id']: mod['state'] for mod in status['mods']} for status in result.statuses]
        assert states[0] == {'alpha': 'loaded', 'zeta': 'loaded'} and states[-1] == {'alpha': 'active', 'zeta': 'active'}, states
        assert {'alpha': 'loaded', 'zeta': 'active'} in states, 'every step is written: %s' % states
        last = result.status
        assert (last['side'], last['mode'], last['profile'], last['ready'], last['exe']) == (side, 'profile', 'test', False, game.exe)
        assert last['exeSize'] == os.path.getsize(game.path(game.exe)) and last['mods'][0]['status'] == 1, last
        assert {'resolve', 'load', 'start', 'warmup'} >= {session['stage'] for session in result.sessions}
        session = game.json('esl/state/session.json')
        assert (session['stage'], session['currentMod'], session['ended']) == ('warmup', '', 'clean'), session
        assert session['snapshot'] == game.snapshot('alpha', 'zeta')
        assert not result.find('alpha stop'), 'no stop at the normal end'
        assert ' INFO  [alpha] started second line\r\n' in game.log(), game.log()


def test_tick_periods():
    game = Game('ticks').add_mod('fast').add_mod('normal').add_mod('tiny').profile('fast', 'normal', 'tiny')
    result = game.run('--winmm', 20, '--run', 5200, fast='tick_ms=100', tiny='tick_ms=1')
    for name, period in ('fast', 100), ('normal', 500), ('tiny', 50):
        times = [event[0] for event in result.find(name + ' tick')]
        gaps = [after - before for before, after in zip(times, times[1:])]
        middle = (times[-1] - times[0]) / len(gaps)
        print('      %s: %d ticks, wanted %d ms, average %.1f ms, median %.1f ms' % (name, len(times), period, middle, statistics.median(gaps)))
        assert period * 0.9 <= middle <= period * 1.35, (name, middle)


def test_game_without_winmm():
    result = two_mods('no-winmm').run('--winmm', -1, '--run', 3800)
    opened = result.first('alpha open')[0]
    assert 2950 <= opened <= 3700, opened
    # A mod that brings winmm.dll with it says nothing about the game: the full time passes.
    game = two_mods('early-winmm')
    game.write('dinput8-chain.ini', '[Chain]\nchained.dll\n')
    shutil.copy(os.path.join(TESTS, 'chain_testmod.dll'), game.path('chained.dll'))
    result = game.run('--winmm', 100, '--run', 3800, chained='winmm')
    assert result.first('alpha open')[0] >= 2950, result.names()


def test_build_number():
    game = two_mods('library/steamapps/common/game')
    with open(os.path.join(game.dir, '..', '..', 'appmanifest_1203620.acf'), 'w') as file:
        file.write('"AppState"\n{\n\t"appid"\t"1203620"\n\t"installdir"\t"game"\n\t"buildid"\t\t"27410447"\n}\n')
    result = game.run(*SHORT)
    assert result.status['gameBuild'] == '27410447' and result.mod('alpha')['testedBuild'] is True, result.status
    assert 'build=27410447' in result.first('alpha open')[3]


def test_text_of_the_mod():
    game = Game('mod-text').add_mod('alpha').add_mod('beta').profile('alpha', 'beta')
    game.write('shroudtopia.json', '{}')
    result = game.run('--winmm', 20, '--run', 900, alpha='status=3', beta='bad_text,tick_ms=50')
    assert result.mod('alpha')['status'] == 3 and result.mod('alpha')['modText'] == 'Text vom Mod \xe4', result.status
    assert result.mod('beta')['status'] == 4 and result.mod('beta')['modText'] == 'quote " control \x01 broken ?', result.status
    assert 'legacy=1' in result.first('alpha open')[3]


def test_settings_folder():
    game = two_mods('settings')
    game.write('esl/config/_vorlage/alpha/settings.json', '{"a": 1}')
    game.write('esl/config/_vorlage/alpha/sub/b.txt', 'b')
    game.write('esl/config/_vorlage/beta/settings.json', '{"a": 1}')
    game.write('esl/config/test/beta/settings.json', '{"a": 2}')
    game.run(*SHORT)
    assert game.read('esl/config/test/alpha/settings.json') == '{"a": 1}' and game.read('esl/config/test/alpha/sub/b.txt') == 'b'
    assert game.read('esl/config/test/beta/settings.json') == '{"a": 2}', 'existing settings stay'
    assert os.path.exists(game.path('esl/data/alpha/written-by-mod.txt')) and not os.path.exists(game.path('esl/config/test/alpha.neu'))


# --- 3. Safe start: every row of the table in 4.3 ---

def test_row_clean_and_no_file():
    game = two_mods('row-clean')
    for _ in range(2):
        result = game.run(*PATIENT)
        assert result.status['mode'] == 'profile' and set(result.states().values()) == {'active'}
    # A short process, like the first one before Steam starts the game again.
    game.run('--run', 0)
    assert game.json('esl/state/session.json')['ended'] == 'clean'
    assert game.run(*SHORT).status['mode'] == 'profile'


def test_row_damaged_or_empty_mod():
    game = two_mods('row-damaged')
    for text in '{ "schema": 1, "pid"', '', '[]', '{"schema": 9}':
        game.write('esl/state/session.json', text)
        result = game.run(*SHORT)
        assert result.status['mode'] == 'safe' and result.status['mods'] == [] and result.status['fallbackReason'], result.status
        assert not result.find('alpha')
        assert game.run(*SHORT).status['mode'] == 'profile', 'lasts one start'
    for stage in 'resolve', 'load', 'start':
        result = game.marker(stage).run(*SHORT)
        assert result.status['mode'] == 'safe' and not result.find('alpha'), stage
    assert not os.path.exists(game.path('esl/state/quarantine.json'))


def test_row_process_still_runs():
    game = two_mods('row-second')
    first = game.start('--winmm', 20, '--run', 8000)
    marker = '{}'
    for _ in range(60):  # not a fixed time: other builds may slow this process down
        time.sleep(0.1)
        if os.path.exists(game.path('esl/state/session.json')):
            try:
                marker = game.read('esl/state/session.json') or '{}'
                if json.loads(marker).get('stage') == 'warmup':
                    break
            except (OSError, ValueError):
                pass  # just being replaced
    assert json.loads(marker).get('stage') == 'warmup', marker
    second = game.start(*SHORT)
    result = game.watch(second)
    assert result.code == CODE and result.status['mode'] == 'profile' and set(result.states().values()) == {'active'}, result.status
    assert first.poll() is None and game.read('esl/state/session.json') == marker, 'the marker stays with the first instance'
    assert first.wait(20) == CODE
    assert game.json('esl/state/session.json')['ended'] == 'clean'
    # Same pid, other creation time: that process is gone.
    result = game.marker('start', 'alpha', pid=os.getpid()).run(*SHORT)
    assert result.states() == {'alpha': 'quarantined', 'beta': 'active'}


def kill_step(name, how, stage, code):
    """The process dies while alpha is being called. The next start leaves alpha out, beta runs."""
    game = two_mods(name)
    game.run(*SHORT, code=code, alpha=how)
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['currentMod'], session['ended']) == (stage, 'alpha', ''), session
    # Longer than SHORT: the first tick comes after 500 ms, and on a busy PC the start alone takes a while.
    result = game.run('--winmm', 20, '--run', 1500)
    assert result.status['mode'] == 'profile' and result.states() == {'alpha': 'quarantined', 'beta': 'active'}, result.status
    assert len(result.find('beta tick')) >= 1 and not result.find('alpha'), result.names()
    entry = game.json('esl/state/quarantine.json')
    assert not validate(schema('quarantine'), entry), entry
    assert entry['mods'][0]['id'] == 'alpha' and entry['mods'][0]['reason'] == 'crash_in_' + stage, entry
    return game


def test_row_mod_in_load_or_start():
    kill_step('row-load', 'kill_attach', 'load', KILLED)
    kill_step('row-open', 'kill_open', 'start', KILLED)
    game = kill_step('row-start', 'kill_start', 'start', KILLED)
    # It stays off, until the DLL changes ...
    assert game.run(*SHORT).states()['alpha'] == 'quarantined'
    with open(game.path('esl/mods/alpha/alpha.dll'), 'ab') as file:
        file.write(b'\0')
    manifest = game.json('esl/mods/alpha/esl.mod.json')
    manifest['files']['alpha.dll'] = sha256(game.path('esl/mods/alpha/alpha.dll'))
    game.write('esl/mods/alpha/esl.mod.json', manifest)
    assert game.run(*SHORT).states()['alpha'] == 'active'
    # ... or the user releases it.
    game.marker('start', 'alpha')
    assert game.run(*SHORT).states()['alpha'] == 'quarantined'
    game.mode(clearQuarantine=['alpha'])
    assert game.run(*SHORT).states()['alpha'] == 'active'
    assert 'clearQuarantine' not in game.json('esl/state/mode.json') and game.json('esl/state/quarantine.json')['mods'] == []
    assert game.run(*SHORT).states()['alpha'] == 'active'


def test_row_detach_with_current_mod():
    """ExitProcess inside start, as a crash handler does it: the detach runs, but it is no clean end."""
    kill_step('row-detach', 'exit_start', 'start', 0)
    kill_step('row-detach-open', 'exit_open', 'start', 0)
    # From another thread, as the error handling of a runtime library does it.
    for code in CRASHES:
        kill_step('row-detach-%x' % code, 'thread_start,code=0x%x' % code, 'start', code)


def test_row_normal_end_during_start():
    """The game ends normally on its own thread while a mod still starts, as before the restart by Steam."""
    game = two_mods('row-normal-end')
    slow = lambda code: game.run('--winmm', 5, '--run', 200, '--exit', code, code=code, alpha='start_takes=900')
    slow(0)
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['currentMod'], session['ended']) == ('start', '', 'clean'), session
    assert not validate(schema('session'), session), session
    assert game.run(*SHORT).states() == {'alpha': 'active', 'beta': 'active'}
    # A crash code in the same moment is still no clean end.
    slow(GAME_CRASH)
    assert game.json('esl/state/session.json')['currentMod'] == 'alpha'
    assert game.run(*SHORT).states() == {'alpha': 'quarantined', 'beta': 'active'}


def test_row_ended_by_a_thread_of_the_mod():
    """It looks like a normal end, but the game would never get past this mod: the third time is the last."""
    game = two_mods('row-thread')
    for count in 1, 2, 3:
        result = game.run(*SHORT, code=3, alpha='thread_start,code=3')
        assert result.status['mode'] == 'profile' and result.find('alpha start'), count
        session = game.json('esl/state/session.json')
        assert not validate(schema('session'), session), session
        assert session['ended'] == 'clean' and [session.get('endedDuring', {}).get(key) for key in ('id', 'count')] == ['alpha', count], session
        # The short process before Steam starts the game again must not hide it.
        game.run('--winmm', -1, '--run', 0)
    result = game.run(*SHORT, alpha='thread_start,code=3')
    assert result.states() == {'alpha': 'quarantined', 'beta': 'active'}, result.status
    entry = game.json('esl/state/quarantine.json')
    assert not validate(schema('quarantine'), entry) and entry['mods'][0]['reason'] == 'ended_in_start', entry
    # Two early ends, then a start that gets through: forgotten.
    game.mode(clearQuarantine=['alpha'])
    for _ in range(2):
        for _ in range(2):
            game.run(*SHORT, code=3, alpha='thread_start,code=3')
        assert set(game.run(*PATIENT).states().values()) == {'active'}


def test_row_normal_end_at_any_moment():
    """The end can cut the host thread off between any two steps of writing the marker. Readers make it slower."""
    game = Game('row-any-moment')
    names = ['mod%d' % i for i in range(6)]
    for name in names:
        game.add_mod(name)
    game.profile(*names)
    path, stop = game.path('esl/state/session.json'), threading.Event()

    def read():
        while not stop.is_set():
            read_shared(path)

    reader = threading.Thread(target=read)
    reader.start()
    moments = random.Random(1)
    wrong = []
    try:
        for _ in range(120):
            wait = moments.randrange(140)
            if os.path.exists(path):
                os.remove(path)     # each end counts alone, see row_ended_by_a_thread_of_the_mod
            code = game.start('--winmm', 0, '--run', wait).wait(30)
            assert code == CODE, (code, wait, game.read('fakegame.log'), game.log())
            session = json.loads(game.read('esl/state/session.json'))
            if session['ended'] != 'clean' or session['currentMod']:
                wrong.append((wait, session['stage'], session['currentMod']))
    finally:
        stop.set()
        reader.join()
    assert not wrong, '%d of 120 ends are not clean: %s' % (len(wrong), wrong)
    assert set(game.run(*PATIENT).states().values()) == {'active'}


def test_row_warmup_without_last_good():
    game = two_mods('row-warmup')
    game.run('--winmm', 20, '--run', 3000, '--kill', 700, code=KILLED)
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['currentMod'], session['ended']) == ('warmup', '', ''), session
    result = game.run(*SHORT)
    assert result.status['mode'] == 'safe' and not result.find('alpha') and not result.find('beta'), result.status
    assert game.run(*SHORT).status['mode'] == 'profile', 'lasts one start'


def test_row_warmup_fallback_and_twice():
    game = two_mods('row-fallback').last_good('alpha')
    broken = game.snapshot('alpha', 'beta')
    game.run('--winmm', 20, '--run', 3000, '--kill', 700, code=KILLED)
    result = game.run(*SHORT)
    assert result.status['mode'] == 'fallback' and result.states() == {'alpha': 'active', 'beta': 'fallback_off'}, result.status
    assert result.status['fallbackReason'] and result.mod('beta')['reason']
    # One start later the full set is tried again. It breaks a second time: now it stays off.
    result = game.run('--winmm', 20, '--run', 3000, '--kill', 700, code=KILLED)
    assert result.status['mode'] == 'profile'
    for _ in range(3):
        result = game.run(*SHORT)
        assert result.status['mode'] == 'fallback' and result.states() == {'alpha': 'active', 'beta': 'fallback_off'}, result.status
    entry = game.json('esl/state/quarantine.json')
    assert not validate(schema('quarantine'), entry) and [item['snapshot'] for item in entry['snapshots']] == [broken], entry
    # Another choice of mods is another set.
    game.add_mod('gamma').profile('alpha', 'gamma')
    assert game.run(*SHORT).status['mode'] == 'profile'
    game.profile('alpha', 'beta')
    assert game.run(*SHORT).status['mode'] == 'fallback'
    game.mode(clearQuarantine=['beta'])
    assert game.run(*SHORT).status['mode'] == 'profile'


def test_row_warmup_same_as_last_good():
    game = two_mods('row-same').last_good('alpha', 'beta')
    game.run('--winmm', 20, '--run', 3000, '--kill', 700, code=KILLED)
    assert game.run(*SHORT).status['mode'] == 'safe'
    assert game.run(*SHORT).status['mode'] == 'profile'


def test_row_warmup_crash_handler():
    """The game handles its crash itself and calls ExitProcess: the detach runs, but it is no clean end."""
    for code in CRASHES:
        game = two_mods('row-crash-code-%x' % code)
        game.run('--winmm', 20, '--run', 700, '--exit', signed(code), code=code)
        session = game.json('esl/state/session.json')
        assert (session['stage'], session['currentMod'], session['ended']) == ('warmup', '', ''), (code, session)
        result = game.run(*SHORT)
        assert result.status['mode'] == 'safe' and not result.find('alpha'), (code, result.status)
    # Any other code is a normal end, also the one of Ctrl+C.
    for code in 0, 1, CONTROL_C:
        game.run('--winmm', 20, '--run', 700, '--exit', signed(code), code=code)
        assert game.run(*SHORT).status['mode'] == 'profile', code


def test_row_loaded_but_not_started():
    """The DLLs are loaded, winmm.dll is not there yet, no mod is being called. The game dies twice."""
    for name, arguments, code in (('kill', ('--run', 2000, '--kill', 400), KILLED),
                                  ('exit', ('--run', 400, '--exit', GAME_CRASH), GAME_CRASH)):
        game = two_mods('row-not-started-' + name)
        crash = lambda: game.run('--winmm', 2500, *arguments, code=code)
        crash()
        session = game.json('esl/state/session.json')
        assert (session['stage'], session['currentMod'], session['ended']) == ('start', '', ''), session
        result = game.run(*SHORT)
        assert result.status['mode'] == 'safe' and set(result.states().values()) == {'fallback_off'}, result.status
        assert 'Loader selbst' not in result.status['fallbackReason'], result.status
        assert crash().status['mode'] == 'profile', 'the safe start lasts one start'
        for _ in range(3):
            assert game.run(*SHORT).status['mode'] == 'safe', 'the second time the set stays off'
        entry = game.json('esl/state/quarantine.json')
        assert [item['snapshot'] for item in entry['snapshots']] == [game.snapshot('alpha', 'beta')] and entry['mods'] == [], entry


def test_row_ready():
    game = two_mods('row-ready')
    result = game.marker('ready', snapshot=game.snapshot('alpha', 'beta')).run(*SHORT)
    assert result.status['mode'] == 'profile' and set(result.states().values()) == {'active'}


def chained(name, *names):
    game = two_mods(name)
    game.write('dinput8-chain.ini', '; other mods\n[Chain]\n' + ''.join(entry + '\n' for entry in names))
    for entry in names:
        if not os.path.exists(game.path(entry.replace('\\', '/'))) and '..' not in entry and ':' not in entry:
            os.makedirs(os.path.dirname(game.path(entry.replace('\\', '/'))), exist_ok=True)
            shutil.copy(os.path.join(TESTS, 'chain_testmod.dll'), game.path(entry.replace('\\', '/')))
    return game


def test_row_chain_dll_crashes():
    game = chained('chain-crash', 'first.dll', 'second.dll')
    game.run(*SHORT, code=KILLED, second='kill_attach')
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['currentMod']) == ('resolve', 'chain'), session
    result = game.run(*SHORT)
    assert result.status['mode'] == 'safe' and 'second.dll' in result.status['fallbackReason'], result.status
    assert result.find('chain first attach') and result.find('chain second attach') and not result.find('alpha'), 'still loaded, they are not ours'
    assert game.run(*SHORT).status['mode'] == 'profile'
    # A fault that Windows catches itself: the game goes on.
    for how in 'av_attach', 'cpp_attach':
        result = game.run('--dinput', *SHORT, second=how)
        is_loaded_normally(result)


def test_faults_are_caught():
    """C++ exceptions and access violations in every call: the mod fails, the other one keeps ticking."""
    for step in 'open', 'start', 'tick', 'stop':
        for how in 'av', 'cpp', 'so':
            if step == 'stop' and how == 'so':
                continue
            game = two_mods('fault-%s-%s' % (how, step))
            arguments = ['--dinput', '--winmm', 20, '--run', 1100]
            if step == 'stop':
                shutil.copy(game.path('esl/mods/alpha/alpha.dll'), game.path('alpha.dll'))
                arguments += ['--load', game.path('alpha.dll'), 500]
            result = game.run(*arguments, alpha='%s_%s,tick_ms=50' % (how, step), beta='tick_ms=50')
            is_loaded_normally(result)
            assert result.states() == {'alpha': 'failed', 'beta': 'active'}, (how, step, result.status)
            mod = result.mod('alpha')
            assert mod['status'] == 7 and mod['reason'], mod
            assert len(result.find('beta tick')) >= 8, (how, step, result.names())
            last_alpha = [event for event in result.events if event[3].startswith('alpha')][-1]
            after = [event for event in result.find('beta tick') if event[0] > last_alpha[0]]
            assert step == 'stop' or len(after) >= 5, 'beta ticks on after the fault'
            session = game.json('esl/state/session.json')
            assert session['ended'] == 'clean' and session['currentMod'] == '', session
        print('      %s: %s' % (step, mod['reason']))


def test_two_stack_overflows():
    """Both on the host thread: the first one must not use up the guard page."""
    game = Game('two-overflows').add_mod('alpha').add_mod('beta').add_mod('gamma').profile('alpha', 'beta', 'gamma')
    result = game.run('--dinput', '--winmm', 20, '--run', 1100, alpha='so_start', beta='so_tick,tick_ms=50', gamma='tick_ms=50')
    is_loaded_normally(result)
    assert result.states() == {'alpha': 'failed', 'beta': 'failed', 'gamma': 'active'}, result.status
    assert len(result.find('gamma tick')) >= 8, result.names()


def test_fault_in_dllmain():
    """Nobody outside of Windows can catch this one. If the DLL has its own copy of the C++ runtime, the
    process ends, but only after the error reporting of Windows, which can take more than a minute. Here
    the user loses patience. The marker keeps the DLL out of the next start."""
    game = two_mods('fault-dllmain')
    process = game.start(*SHORT, alpha='av_attach')
    try:
        process.wait(5)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait()
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['currentMod'], session['ended']) == ('load', 'alpha', ''), session
    assert game.run(*SHORT).states() == {'alpha': 'quarantined', 'beta': 'active'}


def test_mod_gives_up():
    game = two_mods('gives-up')
    result = game.run('--winmm', 20, '--run', 900, alpha='fail_tick,tick_ms=50', beta='tick_ms=50')
    assert result.states() == {'alpha': 'failed', 'beta': 'active'} and result.mod('alpha')['modText'] == 'Kaputt.'
    assert len(result.find('alpha tick')) == 3 and not result.find('alpha stop')
    codes = {'open=2': 'wrong_side', 'start=3': 'conflict', 'start=4': 'failed', 'open=1': 'failed', 'no_start': 'failed'}
    for number, (how, state) in enumerate(codes.items()):
        game = two_mods('result-%d' % number)
        result = game.run(*SHORT, alpha=how)
        assert result.states() == {'alpha': state, 'beta': 'active'}, (how, result.status)
    # A mod that needs a failed one does not start.
    game = Game('needs-failed').add_mod('alpha', requires=[{'id': 'beta'}]).add_mod('beta').add_mod('gamma').profile('alpha', 'beta', 'gamma')
    result = game.run(*SHORT, beta='start=4')
    assert result.states() == {'alpha': 'missing_dep', 'beta': 'failed', 'gamma': 'active'}, result.status
    assert not result.find('alpha open')


def test_mod_gives_up_in_start():
    """After its own ESL_STATUS_FAILED a mod is not called again: no tick, no stop. Nobody builds on it."""
    game = Game('gives-up-in-start').add_mod('alpha').add_mod('beta', requires=[{'id': 'alpha'}]).add_mod('gamma')
    game.profile('alpha', 'beta', 'gamma')
    shutil.copy(game.path('esl/mods/alpha/alpha.dll'), game.path('alpha.dll'))
    result = game.run('--winmm', 20, '--run', 1100, '--load', game.path('alpha.dll'), 150,
                      alpha='status=7,tick_ms=50', gamma='start_takes=400')
    assert result.states() == {'alpha': 'failed', 'beta': 'missing_dep', 'gamma': 'active'}, result.status
    assert not result.find('alpha tick') and not result.find('alpha stop') and not result.find('beta open'), result.names()


def test_second_copy():
    game = Game('second-copy').add_mod('alpha').add_mod('beta', groups=['autoloot']).add_mod('gamma').profile('alpha', 'beta', 'gamma')
    shutil.copy(os.path.join(TESTS, 'testmod.dll'), game.path('gamma.dll'))
    shutil.copy(os.path.join(TESTS, 'chain_testmod.dll'), game.path('AutolootCoop.dll'))
    result = game.run(*PATIENT, '--load', game.path('gamma.dll'), 1500)
    assert result.states() == {'alpha': 'active', 'beta': 'active', 'gamma': 'conflict'} and result.mod('gamma')['status'] == 5
    assert len(result.find('gamma stop')) == 1
    result = game.run(*PATIENT, '--load', 'AutolootCoop.dll', 1500)
    assert result.states() == {'alpha': 'active', 'beta': 'conflict', 'gamma': 'active'}, result.status
    # A copy that is there before us.
    game = chained('copy-in-chain', 'alpha.dll')
    result = game.run(*SHORT)
    assert result.states() == {'alpha': 'conflict', 'beta': 'active'}, result.status


# --- 5. Shroudtopia adapter ---

def old_mod(game, name, dll='shroudtopia_testmod.dll', **changes):
    return game.add_mod(name, dll=dll, entry={'type': 'shroudtopia', 'file': name + '.dll'}, **changes)


def test_adapter():
    game = Game('adapter').add_mod('alpha')
    old_mod(game, 'old_mod')
    game.write('esl/mods/old_mod/mod.json', {'id': 'old_mod', 'shroudtopia': {'default': {'active': False, 'position': 'left', 'size': 5}}})
    game.write('esl/config/test/old_mod/settings.json', {'size': 42, 'flag': True, 'factor': 1.5, 'big': 18446744073709551615,
                                                         'list': [1, 2, 3], 'flags': [True, False]})
    game.profile('alpha', 'old_mod')
    result = game.run('--winmm', 20, '--run', 1800)
    assert result.states() == {'alpha': 'active', 'old_mod': 'active'}, result.status
    names = result.names()
    order = [names.index(result.first('old_mod ' + step)[3]) for step in ('attach', 'Load', 'Activate', 'Update')]
    assert order == sorted(order) and not result.find('old_mod Unload'), names
    assert result.first('old_mod Load')[3] == 'old_mod Load loaded=0 client=1 version=0.1.1'
    assert result.first('old_mod Activate')[3] == 'old_mod Activate loaded=1'
    config = result.first('old_mod config')[3]
    assert config == 'old_mod config left|fallback|42|1|1.500000|18446744073709551615|3|2|2|0|3|7', config
    assert result.first('old_mod folder')[3] == 'old_mod folder=1 configFile=1'
    memory = result.first('old_mod memory')[3]
    assert memory == 'old_mod memory found=2 wrote=1 readOnly=1 badRead=0 near=1 shellcode=0 detour=0', memory
    times = [event[0] for event in result.find('old_mod Update')]
    assert 3 <= len(times) <= 4 and all(430 <= after - before <= 620 for before, after in zip(times, times[1:])), times
    assert not any(event[2] for event in result.find('old_mod') if 'attach' not in event[3]), 'no loader lock'
    log = game.log()
    assert '[old_mod] line through ModContext::Log' in log and log.count('CreateDetour') == 1, log
    generated = game.json('esl/state/adapter/shroudtopia.json')
    assert generated['active'] is True and generated['mods']['old_mod']['active'] is True, generated


def test_adapter_faults():
    for how in 'av', 'cpp':
        for step in 'start', 'tick':
            game = Game('adapter-%s-%s' % (how, step)).add_mod('alpha')
            old_mod(game, 'old_mod').profile('alpha', 'old_mod')
            result = game.run('--winmm', 20, '--run', 1900, old_mod='%s_%s' % (how, step))
            assert result.states() == {'alpha': 'active', 'old_mod': 'failed'}, (how, step, result.status)
            assert len(result.find('alpha tick')) >= 3
    game = Game('adapter-not-a-mod').add_mod('alpha')
    old_mod(game, 'old_mod', dll='chain_testmod.dll').profile('alpha', 'old_mod')
    assert game.run(*SHORT).states() == {'alpha': 'active', 'old_mod': 'failed'}


def test_adapter_side():
    game = Game('adapter-server', side='server').add_mod('alpha')
    old_mod(game, 'client_only')
    old_mod(game, 'both_sides').profile('alpha', 'client_only', 'both_sides')
    result = game.run(*SHORT, both_sides='server')
    assert result.states() == {'alpha': 'active', 'client_only': 'wrong_side', 'both_sides': 'active'}, result.status
    assert not result.find('client_only Load') and 'client=0' in result.first('both_sides Load')[3]


def test_adapter_without_runtime():
    """A copy of the adapter that asks for a runtime DLL that does not exist, as on a PC without it."""
    game = Game('no-runtime').add_mod('alpha')
    old_mod(game, 'old_mod')
    old_mod(game, 'old_two').profile('alpha', 'old_mod', 'old_two')
    with open(os.path.join(BIN, 'esl_shroudtopia.dll'), 'rb') as file:
        data = file.read()
    assert data.count(b'VCRUNTIME140.dll') == 1
    game.write('esl/loader/esl_shroudtopia.dll', data.replace(b'VCRUNTIME140.dll', b'VCRUNTIME14X.dll'))
    result = game.run('--dinput', *SHORT)
    is_loaded_normally(result)
    assert result.states() == {'alpha': 'active', 'old_mod': 'failed', 'old_two': 'failed'}, result.status
    assert 'Microsoft Visual C++ Runtime (x64) fehlt' in result.mod('old_mod')['reason']
    print('      ' + result.mod('old_mod')['reason'])


def test_adapter_with_published_mods():
    source = os.environ.get('ESL_TEST_SHROUDTOPIA_MODS')
    if not source:
        return 'skipped, ESL_TEST_SHROUDTOPIA_MODS is not set'
    game = Game('published', side='server').add_mod('alpha')
    ids = sorted(entry for entry in os.listdir(source) if os.path.isfile(os.path.join(source, entry, entry + '.dll')))
    assert ids, 'no mods in the folder'
    for name in ids:
        shutil.copytree(os.path.join(source, name), game.path('probe/mods/' + name))
        config = game.path('probe/shroudtopia.json')
        game.write('probe/shroudtopia.json', {'active': True, 'mods': {name: {'active': True}}})
        output = subprocess.run([os.path.join(TESTS, 'adapter_probe.exe'), config, game.path('probe/mods'), name,
                                 game.path('probe/mods/%s/%s.dll' % (name, name))], cwd=game.path('probe'), capture_output=True,
                                creationflags=NO_WINDOW, timeout=30)
        text = output.stdout.decode('utf-8')
        print('      ' + text.strip().replace('\r', '').replace('\n', '\n      '))
        assert output.returncode == 0 and 'create=0 fitsServer=0' in text and 'after Load loaded=1 active=0' in text, output.returncode
        assert 'LOG 1 ' in text, 'the mod logs through our std::function'
        old_mod(game, name, dll=os.path.join(source, name, name + '.dll'))
    # Behind the whole loader on a server: loaded, asked for its data, refused, never called.
    result = game.profile('alpha', *ids).run(*SHORT)
    assert result.states() == {'alpha': 'active', **{name: 'wrong_side' for name in ids}}, result.status


# --- 6. dinput8.dll and the chain file ---

def test_chain_file():
    game = chained('chain', 'one.dll', 'sub\\two words.dll', 'ONE.dll')
    text = game.read('dinput8-chain.ini') + 'missing.dll\nC:\\Windows\\System32\\version.dll\n..\\up.dll\nesl-loader.dll\nbad.dll ; comment\n'
    game.write('dinput8-chain.ini', text)
    shutil.copy(os.path.join(BIN, 'dinput8.dll'), game.path('esl-loader.dll'))
    game.write('bad.dll', 'MZ')
    result = game.run('--dinput', *SHORT)
    is_loaded_normally(result)
    names = result.names()
    assert [name for name in names if name.startswith('chain')] == ['chain one attach', 'chain two words attach'], names
    assert names.index('chain two words attach') < names.index('alpha attach') < names.index('exe static constructor'), names
    assert result.first('chain one attach')[1] == result.first('exe main')[1]
    assert set(result.states().values()) == {'active'} and len(result.find('alpha open')) == 1
    log = game.log()
    for part in ('one.dll loaded', 'missing.dll is missing', 'esl-loader.dll is this loader, skipped', 'bad.dll cannot be loaded, error 193',
                 '2 lines with a path that is not allowed'):
        assert part in log, (part, log)


def test_chain_without_mods():
    """Off, and also without the core: the DLLs of other mods must not vanish because of us."""
    game = chained('chain-off', 'one.dll')
    game.mode(mode='off')
    result = game.run('--dinput', *SHORT)
    is_loaded_normally(result)
    assert result.find('chain one attach') and result.status['mode'] == 'off' and not result.find('alpha')
    assert not os.path.exists(game.path('esl/state/session.json'))
    os.remove(game.path('esl/loader/esl_core.dll'))
    assert game.run('--dinput', *SHORT).find('chain one attach')


def test_we_are_in_the_chain():
    """Another loader owns dinput8.dll and loads ours later under another name."""
    game = two_mods('late')
    shutil.copy(os.path.join(BIN, 'dinput8.dll'), game.path('esl-loader.dll'))
    shutil.copy(os.path.join(WINDOWS, 'System32', 'dinput8.dll'), game.path('dinput8.dll'))
    result = game.run('--dinput', '--winmm', 20, '--run', 3800, '--load', 'esl-loader.dll', 200)
    is_loaded_normally(result)
    assert result.states() == {'alpha': 'active', 'beta': 'active'} and len(result.find('alpha open')) == 1, result.names()


# --- 8. Unfinished installation ---

def test_unfinished_installation():
    game = two_mods('journal')
    shutil.copy(os.path.join(ROOT, 'tests/fixtures/contracts/examples/journal.json'), game.path('esl/state/journal.json'))
    result = game.run('--dinput', *SHORT)
    is_loaded_normally(result)
    assert (result.status['mode'], result.status['fallbackReason']) == ('safe', 'Installation nicht abgeschlossen'), result.status
    assert not result.find('alpha') and not result.find('beta') and set(result.states().values()) == {'fallback_off'}
    os.remove(game.path('esl/state/journal.json'))
    handle = kernel32.CreateFileW(game.path('esl/state/operation.lock'), 0x40000000, 0, None, 2, 0x04000000, None)
    result = game.run(*SHORT)
    assert (result.status['mode'], result.status['fallbackReason']) == ('safe', 'Installation nicht abgeschlossen'), result.status
    assert not result.find('alpha')
    kernel32.CloseHandle(handle)
    assert game.run(*SHORT).status['mode'] == 'profile'
    # The installation was cut off before the profile was there: the reason stays the same.
    game.write('esl/state/journal.json', '{}')
    os.rename(game.path('esl/profiles/test.json'), game.path('esl/profiles/later.json'))
    assert game.run(*SHORT).status['fallbackReason'] == 'Installation nicht abgeschlossen'
    os.rename(game.path('esl/profiles/later.json'), game.path('esl/profiles/test.json'))
    os.remove(game.path('esl/state/journal.json'))
    # A lock file that a killed launcher left behind is not held by anybody.
    game.write('esl/state/operation.lock', '')
    assert game.run(*SHORT).status['mode'] == 'profile'


# --- The install guides ---

def test_examples_in_the_guides():
    """The client needs two files. The server needs none, its guide shows how to switch off."""
    for side, count in ('client', 2), ('server', 1):
        with open(os.path.join(ROOT, 'loader', 'ANLEITUNG-%s.txt' % side), encoding='utf-8') as file:
            text = file.read()
        found = re.findall(r'^     (esl[\\/]\S+\.json)\n(       \{.*?)\n\n', text, re.S | re.M)
        assert len(found) == count, found
        # The old package with Loot Magnet left its own guide behind.
        assert side == 'client' or 'Die alte ANLEITUNG.txt im Serverordner kannst du l\xf6schen, sie gilt nicht mehr.' in ' '.join(text.split())
        game = Game('guide-' + side, side=side)
        mods = ['loot_mod_server']
        for path, content in found:
            value = json.loads(content)
            errors = validate(schema('profile' if 'profiles' in path else 'mode'), value)
            assert not errors, errors
            game.write(path.replace('\\', '/'), content)
            mods = list(value.get('mods', {})) or mods
        for mod in mods:
            game.add_mod(mod)
        result = game.run(*SHORT)
        if side == 'server':
            assert result.status['mode'] == 'off' and result.status['mods'] == [], result.status
            # This file names no profile. So "profile" in it would not be enough, and the guide says to delete it.
            game.write('esl/state/mode.json', content.replace('off', 'profile'))
            assert game.run(*SHORT).status['mode'] == 'off' and 'Zum Einschalten die Datei wieder l\xf6schen.' in text
            os.remove(game.path('esl/state/mode.json'))
            result = game.run(*SHORT)
        assert result.states() == {mod: 'active' for mod in mods}


# --- A server without the window ---

def server(name, *mods):
    """As after unpacking the loader and the mods: no profile, no mode.json."""
    game = Game(name, side='server')
    for mod in mods:
        game.add_mod(mod)
    return game


def shown(output):
    """The lines of the loader in the output of the server, UTF-8."""
    assert output.count(b'\r\n') == output.count(b'\n'), output
    return [line[13:] for line in output.decode('utf-8').splitlines() if line.startswith('[ESL Loader] ')]


def started(*mods):
    """What a server without mode.json shows at least."""
    return ['Version %s, server build unknown' % VERSION,
            'mode profile, profile "standard", no mode.json: all mods for the server are on'] + [mod + ': active' for mod in mods]


def test_server_without_mode_file():
    """Two zips are enough. Nothing is written that a later choice would have to know."""
    game = server('no-mode-server', 'alpha', 'beta').add_mod('gamma', sides=['client'])
    game.write('esl/mods/broken/esl.mod.json', '{')
    states = {'alpha': 'active', 'beta': 'active', 'broken': 'bad_manifest', 'gamma': 'wrong_side'}
    for _ in range(2):
        result = game.run(*SHORT)
        assert result.states() == states, result.status
        assert (result.status['mode'], result.status['profile'], result.status['fallbackReason']) == ('profile', 'standard', ''), result.status
    assert not os.path.exists(game.path('esl/state/mode.json')) and not os.path.exists(game.path('esl/profiles'))
    assert os.path.exists(game.path('esl/config/standard/alpha/written-by-mod.txt'))
    # The safe start works as with a profile. The guide says how to go on without the window.
    game.run(*SHORT, code=KILLED, alpha='kill_start')
    assert game.run(*SHORT).states() == {**states, 'alpha': 'quarantined'}
    os.remove(game.path('esl/state/quarantine.json'))
    assert game.run(*SHORT).states() == states
    # Every file that is there keeps its meaning.
    for text, mode in ('{"schema": 1, "mode": "off"}', 'off'), ('{', 'off'), ('{"schema": 1, "mode": "profile", "profile": "standard"}', 'safe'):
        game.write('esl/state/mode.json', text)
        result = game.run(*SHORT)
        assert result.status['mode'] == mode and not result.find('alpha'), result.status
    game.write('esl/profiles/standard.json', {'schema': 1, 'id': 'standard', 'name': 'Standard', 'side': 'server', 'mods': {'beta': {'enabled': True}}})
    assert game.run(*SHORT).states() == {'alpha': 'disabled', 'beta': 'active', 'broken': 'disabled', 'gamma': 'disabled'}
    assert server('no-mode-empty').run(*SHORT).status['mods'] == []


def test_server_from_the_old_package():
    """Up to 0.11.0 a package with loader, mod and settings brought these files. They stay and count."""
    game = server('old-package', 'loot_mod_server', 'other')
    settings = 'esl/config/standard/loot_mod_server/loot_server_settings.json'
    files = {'esl/profiles/standard.json': {'schema': 1, 'id': 'standard', 'name': 'Standard', 'side': 'server',
                                            'mods': {'loot_mod_server': {'enabled': True}}},
             'esl/state/mode.json': {'schema': 1, 'mode': 'profile', 'profile': 'standard', 'changedAt': '2026-01-01T00:00:00Z',
                                     'changedBy': 'manual'},
             settings: {'schema': 1, 'revision': 3, 'enabled': True, 'players': {}}}
    for path, content in files.items():
        game.write(path, content)
    assert game.run(*SHORT).states() == {'loot_mod_server': 'active', 'other': 'disabled'}
    assert {path: game.json(path) for path in files} == files


def test_console_pipe_and_file():
    game = server('console-pipe', 'alpha', 'beta')
    process = game.start(*SHORT, '--print', 50, popen={'stdout': subprocess.PIPE}, alpha='status=1,warn', beta='start=4')
    output, _ = process.communicate(timeout=30)
    lines = shown(output)
    print('      ' + '\n      '.join(lines))
    assert process.returncode == CODE and set(started('alpha')) <= set(lines), lines
    for line in ('alpha: loaded', 'alpha: Text vom Mod \xe4', 'WARN alpha: careful \xfc key 0x... code 0xC0000005',
                 'ERROR beta: failed, Die Mod konnte nicht starten (Fehler 4).'):
        assert lines.count(line) == 1, (line, lines)
    assert any(line.startswith('alpha 1.0.0 ') and 'chosen' in line for line in lines), lines
    assert 'second line' in game.log() and not any('second line' in line or 'decided' in line for line in lines), lines
    assert b'0123456789abcdef' not in output and output.endswith(b'.' * 49 + b'\r\n'), output

    game = server('console-file', 'alpha')
    with open(game.path('out.txt'), 'wb') as file:
        file.write(b'before\r\n')
        file.flush()
        game.run(*SHORT, '--print', 50, popen={'stdout': file})
    with open(game.path('out.txt'), 'rb') as file:
        output = file.read()
    assert output.startswith(b'before\r\n') and output.endswith(b'.' * 49 + b'\r\n'), output
    assert set(started('alpha')) <= set(shown(output)), output

    game = two_mods('console-client')
    process = game.start(*SHORT, popen={'stdout': subprocess.PIPE})
    assert process.communicate(timeout=30)[0] == b'' and process.returncode == CODE, 'nothing on the side of the game'


def test_console_window():
    """A real console, without a window. Its code page stays what it was."""
    game = server('console-window', 'alpha')
    result = game.run(*SHORT, '--screen', popen={'stdin': None, 'stdout': None, 'stderr': None}, alpha='status=1')
    lines = ''.join(event[3][7:].ljust(1) for event in result.find('screen '))
    for text in started('alpha') + ['alpha: Text vom Mod \xe4']:
        assert '[ESL Loader] ' + text in lines, (text, result.find('screen'))


def test_console_missing_or_invalid():
    """No output at all, or a number that is none: a closed handle, the process itself, something that cannot be written."""
    def handles(value):
        value %= 1 << 64
        return {'stdin': None, 'stdout': None, 'stderr': None, 'startupinfo': subprocess.STARTUPINFO(
            dwFlags=subprocess.STARTF_USESTDHANDLES, hStdInput=value, hStdOutput=value, hStdError=value)}
    detached = {'stdin': None, 'stdout': None, 'stderr': None, 'creationflags': 0x00000008}
    cases = {'detached': detached, 'none': handles(0), 'minus': handles(-1), 'thread': handles(-2), 'closed': handles(0x7FF0)}
    cases.update(('small-%d' % value, handles(value)) for value in range(4, 100, 16))    # what the child happens to have there
    for name, popen in cases.items():
        game = server('console-' + name, 'alpha')
        assert game.run(*SHORT, popen=popen).states() == {'alpha': 'active'}, name
    with open(os.path.join(ROOT, 'version.txt'), 'rb') as file:
        assert server('console-read-only', 'alpha').run(*SHORT, popen={'stdout': file}).states() == {'alpha': 'active'}
    end, out = os.pipe()
    os.close(end)
    assert server('console-broken', 'alpha').run(*SHORT, popen={'stdout': out}, alpha='flood=2000').states() == {'alpha': 'active'}
    os.close(out)


def test_console_that_nobody_reads():
    """The server goes on, its log is complete and it ends at once. The pipe keeps room for its own output, also while the loader tries again."""
    for name, before in ('fresh', 0), ('full', 4096), ('almost', 4000):
        end, out = os.pipe()                    # 4096 bytes
        assert os.write(out, b'x' * before) == before
        game = server('unread-' + name, 'alpha')
        printed = 0 if before else 1000
        result = game.run('--winmm', 20, '--run', 700 if before else 3500, '--print', printed, popen={'stdout': out}, alpha='flood=3000,warn')
        os.close(out)
        assert result.states() == {'alpha': 'active'} and result.mod('alpha')['modText'] == 'Text 1', result.status
        assert len(result.find('exe printed')) == (printed > 0), result.names()
        assert result.first('exe end')[0] < 5000 and 'alpha: active' in game.log() and 'careful' in game.log(), result.events
        output = b''
        while data := os.read(end, 65536):
            output += data
        os.close(end)
        assert len(output) <= 4096 and output.startswith(b'x' * before), len(output)
        if not before:
            assert shown(output)[:2] == started() and output.endswith(b'.' * 999 + b'\r\n'), output
    # The mod ends the server while the thread waits for the full pipe.
    end, out = os.pipe()
    os.write(out, b'x' * 4096)
    begin = time.time()
    server('unread-exit', 'alpha').run(*SHORT, popen={'stdout': out}, alpha='flood=3000,exit_start,code=5', code=5)
    assert time.time() - begin < 10
    # A server that ends itself before the program has run.
    server('unread-early', 'alpha').run(*SHORT, popen={'stdout': out}, alpha='exit_attach,code=5', code=5)
    # Read late: the lines that waited come after all.
    game = server('unread-late', 'alpha')
    process = game.start('--winmm', 20, '--run', 4000, popen={'stdout': out})
    os.close(out)
    time.sleep(1.5)
    output = b''
    while data := os.read(end, 65536):
        output += data
    os.close(end)
    assert process.wait(30) == CODE and set(started('alpha')) <= set(shown(output[4096:])), output[4096:]


def test_console_with_a_waiting_reader():
    """Windows takes a waiting read off the free room of the pipe. The lines come all the same, while the server itself is quiet."""
    # Bytes per read of a pipe with 4096, seconds until the first one. Late: what is written before that lies unread.
    for size, late in (1024, 0), (3500, 0), (4095, 0), (4096, 0), (8192, 0), (3500, 1.6):
        end, out = os.pipe()
        output = []

        def read():
            time.sleep(late)
            while data := os.read(end, size):
                output.append(data)
        reader = threading.Thread(target=read, daemon=True)
        reader.start()
        time.sleep(0 if late else 0.2)
        process = server('reader-%d-%d' % (size, late > 0), 'alpha').start('--winmm', 20, '--run', 6000, popen={'stdout': out}, alpha='flood=100')
        os.close(out)
        time.sleep(5)
        quiet, running = b''.join(output), process.poll() is None
        assert process.wait(30) == CODE
        reader.join(10)
        os.close(end)
        assert running and set(started('alpha') + ['alpha: Text 1']) <= set(shown(quiet)), (size, late, len(quiet), quiet[-200:])


def test_console_reader_that_comes_late():
    """The pause between the tries got long while nobody read. As soon as the pipe has room again it is short."""
    end, out = os.pipe()
    output, late = [], 8                        # tries after 1, 3 and 7 s, the next one would be after 15 s

    def read():
        time.sleep(late)
        while sum(map(len, output)) < 1000:
            output.append(os.read(end, 512))
        time.sleep(0.6)                         # half of the pipe is full again
        while data := os.read(end, 3500):       # takes more than half of the free room while it waits
            output.append(data)
    reader = threading.Thread(target=read, daemon=True)
    reader.start()
    process = server('reader-pause', 'alpha').start('--winmm', 20, '--run', 17000, popen={'stdout': out}, alpha='flood=200')
    os.close(out)
    time.sleep(late + 4)
    quiet, running = b''.join(output), process.poll() is None
    assert process.wait(30) == CODE
    reader.join(10)
    os.close(end)
    assert running and 'alpha: Text 1' in shown(quiet), (len(quiet), quiet[-200:])


# --- The real 60 seconds, next to the other tests ---

class Ready(threading.Thread):
    """Three games for more than 60 s: all is fine; a mod refuses to start; a mod faults in its third tick."""

    def __init__(self):
        super().__init__()
        self.good = two_mods('ready')
        self.bad = two_mods('not-ready')
        self.late = two_mods('late-crash')
        self.result = {}
        self.error = None

    def run(self):
        try:
            bad = self.bad.start('--winmm', 20, '--run', 63000, alpha='start=4')
            late = self.late.start('--winmm', 20, '--run', 80000, '--kill', 65000, alpha='av_tick')
            self.result['good'] = self.good.watch(self.good.start('--winmm', 20, '--run', 63000), limit=90)
            assert bad.wait(30) == CODE and late.wait(30) == KILLED
        except BaseException as error:
            self.error = error


READY = None


def test_ready_after_60_seconds():
    READY.join()
    if READY.error:
        raise READY.error
    result, game = READY.result['good'], READY.good
    assert result.code == CODE and [status['ready'] for status in result.statuses][-1] is True, result.status
    last_good = game.json('esl/state/last_good.json')
    assert not validate(schema('last_good'), last_good) and last_good['snapshot'] == game.snapshot('alpha', 'beta'), last_good
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['ended']) == ('ready', 'clean'), session
    ready = next(line for line in game.log().splitlines() if line.endswith('[loader] ready'))
    print('      ' + ready)
    assert READY.bad.json('esl/state/status.json')['ready'] is False


MENU = '[I 00:00:09,927] [GameUi] Entered PreGame\n'
OVERLAY = ('--load', 'esl\\loader\\overlay\\esl_overlay.dll', 50)    # in the real game the Vulkan loader does it


@contextlib.contextmanager
def environment(**values):
    """Variables that the game inherits, as from Steam."""
    before = dict(os.environ)
    os.environ.update(values)
    try:
        yield
    finally:
        os.environ.clear()
        os.environ.update(before)


def with_overlay(game):
    os.makedirs(game.path('esl/loader/overlay'))
    shutil.copy(os.path.join(BIN, 'esl_overlay.dll'), game.path('esl/loader/overlay'))
    shutil.copy(os.path.join(ROOT, 'overlay', 'esl_overlay.json'), game.path('esl/loader/overlay'))
    return game


def menu_note(game):
    """Was the overlay handed to Vulkan in the last start?"""
    with open(game.path('esl/state/session.json'), encoding='utf-8') as file:
        return json.load(file)['menuNote']


def test_line_in_the_main_menu():
    """The core follows the log of the game and tells esl_overlay.dll what to show. Drawing is tests/overlay_gpu.cpp."""
    game = with_overlay(Game('menu_line').add_mod('alpha').add_mod('beta').profile('alpha', 'beta', 'missing'))
    game.write('enshrouded.log', MENU)              # of an earlier game
    time.sleep(0.1)
    with environment(SteamAppId='1203620'):
        process = game.start('--winmm', 20, '--run', 6500, *OVERLAY)
    threading.Thread(target=lambda: (time.sleep(2.5), game.write('enshrouded.log', MENU), time.sleep(2),
                                     game.write('enshrouded.log', MENU + '[I 00:00:17,943] [play] start creation step Init\n')), daemon=True).start()
    result = game.watch(process)
    assert result.code == CODE and set(result.states().values()) == {'active'}, result.status
    lines = [line.split('] ', 2)[-1] for line in game.log().splitlines() if 'main menu' in line]
    assert lines == ['main menu: "ESL Loader: 2 Mods geladen, 1 läuft nicht"', 'main menu closed'], lines


def test_when_there_is_no_line():
    with environment(SteamAppId='1203620'):
        game = Game('menu_none').add_mod('alpha').profile('alpha')
        assert game.run(*SHORT).states() == {'alpha': 'active'}
        assert 'esl\\loader\\overlay is missing' in game.log() and not menu_note(game)
        server = with_overlay(Game('menu_server', side='server').add_mod('alpha').profile('alpha'))
        server.run(*SHORT)
        assert 'main menu' not in server.log() and not menu_note(server), server.log()
        safe = with_overlay(Game('menu_safe').add_mod('alpha').profile('alpha'))
        safe.write('esl/state/journal.json', '{}')
        assert safe.run(*SHORT).status['mode'] == 'safe' and not menu_note(safe), safe.log()
        off = with_overlay(Game('menu_off').add_mod('alpha').profile('alpha'))
        off.run(*SHORT)
        assert menu_note(off), off.log()
        off.write('esl/state/menu_note.json', '{ "show": false }')
        assert off.run(*SHORT).states() == {'alpha': 'active'} and not menu_note(off), off.log()
    direct = with_overlay(Game('menu_direct').add_mod('alpha').profile('alpha'))
    assert direct.run(*SHORT).states() == {'alpha': 'active'}
    assert not menu_note(direct) and 'not started by Steam' in direct.log(), direct.log()


def test_the_game_breaks_with_the_overlay():
    """First the same mods without the overlay. Only if that breaks too, the mods are left out."""
    game = with_overlay(Game('menu_broken').add_mod('alpha').profile('alpha'))
    with environment(SteamAppId='1203620'):
        seen = []
        for code in 42, 42, CODE, CODE:
            status = game.run('--winmm', 20, '--run', 700, '--exit', code, code=code).status
            seen.append((menu_note(game), status['mode'], status['mods'][0]['state']))
        assert seen == [(True, 'profile', 'active'), (False, 'profile', 'active'), (False, 'safe', 'fallback_off'), (True, 'profile', 'active')], seen
        # Two proven cases, as this version of the loader notes them.
        game.write('esl/state/menu_note.json', {'schema': 1, 'loaderVersion': VERSION, 'failures': 2})
        assert game.run(*SHORT).states() == {'alpha': 'active'} and not menu_note(game)
        assert 'broke twice' in game.log(), game.log()


def test_ready_with_a_failed_mod():
    """The game has survived its start. What happens later says nothing about the mods that run."""
    READY.join()
    if READY.error:
        raise READY.error
    assert READY.bad.json('esl/state/session.json')['stage'] == 'ready'
    game = READY.late
    session = game.json('esl/state/session.json')
    assert (session['stage'], session['ended']) == ('ready', ''), session
    seconds = [int(line[11:13]) * 3600 + int(line[14:16]) * 60 + float(line[17:23])
               for line in game.log().splitlines() if 'alpha: failed' in line or '60 s without a fault' in line]
    assert len(seconds) == 2 and (seconds[1] - seconds[0]) % 86400 >= 59.9, 'counted from the last fault: %s' % seconds
    # The good set is what really ran.
    for game in READY.bad, READY.late:
        last_good = game.json('esl/state/last_good.json')
        assert not validate(schema('last_good'), last_good) and last_good['snapshot'] == game.snapshot('beta'), last_good
        assert [mod['id'] for mod in last_good['mods']] == ['beta'], last_good
    result = game.run(*SHORT)
    assert result.status['mode'] == 'profile' and set(result.states().values()) == {'active'}, result.status
    # A later break in the warm-up falls back to it, instead of leaving the user without any mod.
    game.run('--winmm', 20, '--run', 3000, '--kill', 700, code=KILLED)
    result = game.run(*SHORT)
    assert result.status['mode'] == 'fallback' and result.states() == {'alpha': 'fallback_off', 'beta': 'active'}, result.status


def main():
    global READY
    sys.stdout.reconfigure(errors='replace')
    if os.path.exists(RUN):
        shutil.rmtree(RUN)
    os.makedirs(RUN)
    wanted = sys.argv[1:]
    tests = [(name[5:], test) for name, test in globals().items() if name.startswith('test_')]
    tests = [(name, test) for name, test in tests if not wanted or any(text in name for text in wanted)]
    if any(name.startswith('ready') for name, _ in tests):
        READY = Ready()
        READY.start()
    failed = skipped = 0
    for name, test in tests:
        begin = time.time()
        try:
            note = test()
            skipped += note is not None
            print('ok      %-38s %5.1f s %s' % (name, time.time() - begin, note or ''), flush=True)
        except AssertionError as error:
            failed += 1
            print('FAILED  %-38s line %d: %s' % (name, error.__traceback__.tb_next.tb_lineno, str(error)[:1500]), flush=True)
    print('fakegame_test: %d tests, %d failed, %d skipped' % (len(tests), failed, skipped))
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main())
