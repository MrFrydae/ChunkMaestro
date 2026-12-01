"""Private scanner and fixed observation tests; no runtime/product qualification."""
import json
import random
import unittest

from sdk_observation_v1 import _Object, _Reject, _Scanner, _State


def parse(wire, state=None):
    return _Scanner(_State() if state is None else state, wire).parse()


def wire(value):
    return json.dumps(value, separators=(',', ':'), ensure_ascii=True).encode('ascii')


def plain(value):
    if type(value) is _Object:
        return {k: plain(v) for k, v in value.items}
    if type(value) is list:
        return [plain(v) for v in value]
    return value


class ScannerTests(unittest.TestCase):
    def reject(self, data, code, state=None):
        with self.assertRaises(_Reject) as caught:
            parse(data, state)
        self.assertEqual(code, caught.exception.code)
        self.assertEqual((code,), caught.exception.args)

    def test_data_and_object_interface(self):
        data = b'{"a":[{},[0,true,false,null,"\\u007f\\n"]],"\\u0062":1}'
        obj = parse(data)
        self.assertEqual(['a', 'b'], [k for k, v in obj.items])
        self.assertIsNone(obj.spec)
        self.assertIs(obj.missing_optional, False)
        self.assertEqual(json.loads(data), plain(obj))
        self.assertIs(type(parse(b'true')), bool)
        self.assertIs(type(parse(b'1')), int)

    def test_duplicates_and_prefixes(self):
        for data in (b'{"a":0,"a":1}', b'{"a":0,"\\u0061":1}',
                     b'{"":{},"":null}', b'{"a":{"x":0,"x":1}}'):
            self.reject(data, 'E_DUPLICATE')
        self.assertEqual({'': 0, 'a': 1, 'ab': 2}, plain(parse(b'{"":0,"a":1,"ab":2}')))
        s = _State()
        self.reject(b'{"":0,"":1}', 'E_DUPLICATE', s)
        self.assertEqual(2, s.work_categories['duplicate_key_prefix'])
        # Seventeenth attempted key is compared against all sixteen before cap.
        base = b'{' + b','.join(b'"%02d":0' % n for n in range(16))
        s = _State()
        self.reject(base + b',"zz":0}', 'E_RESOURCE', s)
        first = _State()
        parse(base + b'}', first)
        self.assertEqual(48, s.work_categories['duplicate_key_prefix'] - first.work_categories['duplicate_key_prefix'])
        self.reject(base + b',"00":0}', 'E_DUPLICATE')

    def test_grammar(self):
        for data in (b'', b' ', b'[', b'{', b'"', b'"abc', b'tru', b'nul',
                     b'trux', b'{}{}', b'[]x', b'[0,]', b'{"x":0,}', b'{x:0}',
                     b'{"x" 0}', b'[0 1]', b'/*x*/0', b'01', b'00', b'\x0b0'):
            with self.subTest(data=data):
                self.reject(data, 'E_JSON')
        self.assertEqual(0, parse(b' \r\n\t0 \r\t'))

    def test_numbers(self):
        for value in (0, 1, 10, 100, 4294967294, 4294967295):
            self.assertEqual(value, parse(str(value).encode()))
        for data in (b'-0', b'-1', b'0.0', b'1.', b'1e0', b'1E9999',
                     b'NaN', b'Infinity', b'-Infinity', b'+1', b'.1'):
            self.reject(data, 'E_NUMBER_FORM')
        for data in (b'4294967296', b'99999999999999999999999999'):
            self.reject(data, 'E_UINT')
        self.reject(b'4294967296e0', 'E_UINT')
        self.reject(b'01e0', 'E_JSON')

    def test_encoding_controls_escapes(self):
        for c in range(32):
            self.reject(b'"' + bytes([c]) + b'"', 'E_JSON')
            self.assertEqual(chr(c), parse(('"\\u%04x"' % c).encode()))
        for data in (b'\xef\xbb\xbf0', b'"\x80"', b'"\xc3\xa9"', b'0\xff'):
            self.reject(data, 'E_ENCODING')
        for data in (b'"\\q"', b'"\\u0080"', b'"\\uD800"', b'"\\uZZZZ"'):
            self.reject(data, 'E_ESCAPE')
        for data in (b'"\\', b'"\\u0'):
            self.reject(data, 'E_JSON')
        self.assertEqual('"\\/\b\f\n\r\t\x7f', parse(b'"\\"\\\\\\/\\b\\f\\n\\r\\t\\u007F"'))
        self.reject(b'[!,\xff]', 'E_JSON')
        self.reject(b'[-1,\xff]', 'E_NUMBER_FORM')
        self.reject(b'{"a":0,"a":\xff}', 'E_DUPLICATE')

    def test_wire_string_depth_array_object_boundaries(self):
        for n in (65535, 65536):
            self.assertEqual(0, parse(b'0' + b' ' * (n - 1)))
        self.reject(b'0' + b' ' * 65536, 'E_WIRE_SIZE')
        for n in (4095, 4096):
            self.assertEqual('a' * n, parse(wire('a' * n)))
        self.reject(wire('a' * 4097), 'E_RESOURCE')
        self.reject(b'"' + b'\\u0061' * 4097 + b'"', 'E_RESOURCE')
        for n in (7, 8):
            parse(b'[' * (n - 1) + b'0' + b']' * (n - 1))
        self.reject(b'[' * 8 + b'0' + b']' * 8, 'E_RESOURCE')
        for n in (31, 32):
            self.assertEqual(n, len(parse(wire([None] * n))))
        self.reject(wire([None] * 33), 'E_RESOURCE')
        for n in (15, 16):
            self.assertEqual(n, len(parse(wire({str(i): 0 for i in range(n)})).items))
        self.reject(wire({str(i): 0 for i in range(17)}), 'E_RESOURCE')

    def test_global_nodes_members_characters_boundaries(self):
        for n in (511, 512, 513):
            data = wire([[None] * 32 for i in range(15)] + [[None] * (n - 497)])
            if n > 512:
                self.reject(data, 'E_RESOURCE')
            else:
                s = _State()
                scanner = _Scanner(s, data)
                scanner.parse()
                self.assertEqual(n, scanner.nodes)
                self.assertEqual(n * 64, s.storage_categories['nodes'])
        for n in (255, 256, 257):
            data = wire([{chr(65+j): 0 for j in range(min(16, n-i))} for i in range(0, n, 16)])
            if n > 256:
                self.reject(data, 'E_RESOURCE')
            else:
                scanner = _Scanner(_State(), data)
                scanner.parse()
                self.assertEqual(n, scanner.members)
        for n in (16383, 16384, 16385):
            data = wire(['a' * min(4096, n-i) for i in range(0, n, 4096)])
            if n > 16384:
                self.reject(data, 'E_RESOURCE')
            else:
                s = _State()
                parse(data, s)
                self.assertEqual(n, s.storage_categories['decoded_strings'])
        # Keys contribute to the same aggregate.
        self.reject(wire({'x': ['a' * 4096] * 4}), 'E_RESOURCE')

    def test_long_duplicate_prefix_accounting_and_earlier_limits(self):
        value = {'a' * 1023 + chr(65+i): 0 for i in range(16)}
        s = _State()
        self.assertEqual(value, plain(parse(wire(value), s)))
        # 120 candidate pairs, each visits, compares 1024 bytes, concludes.
        self.assertEqual(120 * 1026, s.work_categories['duplicate_key_prefix'])
        self.assertEqual(16384, s.storage_categories['decoded_strings'])
        self.assertLessEqual(s.work_categories['duplicate_key_prefix'], 278560)
        self.assertLessEqual(s.max_checkpoint_gap, 1024)
        self.reject(wire(value)[:-1] + b',"a":0}', 'E_RESOURCE')
        # Resource guard at ninth value masks the future malformed token.
        self.reject(b'[' * 8 + b'!\xff' + b']' * 8, 'E_RESOURCE')
        self.reject(b'"' + b'a' * 4097 + b'\xff"', 'E_RESOURCE')

    def test_budget_edges_and_checkpoint_intervals(self):
        for cap in (0, 1, 1023, 1024, 1025, 2000000):
            s = _State(work_cap=cap, reserve_fixed=False)
            s.debit('memo', max(0, cap-1))
            s.debit('memo', min(1, cap))
            before = (s.work_used, dict(s.work_categories))
            with self.assertRaises(_Reject):
                s.debit('memo')
            self.assertEqual(before, (s.work_used, s.work_categories))
            s.checkpoint()
            self.assertLessEqual(s.max_checkpoint_gap, 1024)
        for cap in (0, 1, 1048576):
            s = _State(storage_cap=cap, reserve_fixed=False)
            s.reserve('nodes', max(0, cap-1))
            s.reserve('nodes', min(1, cap))
            with self.assertRaises(_Reject):
                s.reserve('nodes', 1)
            self.assertEqual(cap, s.storage_used)
        self.assertEqual(74752, _State().storage_used)
        with self.assertRaises(_Reject):
            _State(storage_cap=74751)
        for category, delta in (('bogus', 1), ('nodes', -1), ('nodes', True)):
            with self.assertRaises(_Reject):
                _State().reserve(category, delta)

    def test_failure_before_growth(self):
        s = _State(storage_cap=74752 + 64)
        scanner = _Scanner(s, b'"a"')
        with self.assertRaises(_Reject):
            scanner.parse()
        self.assertEqual(0, scanner.characters)
        self.assertEqual(0, scanner.scratch[0])
        self.assertEqual(0, s.storage_categories['decoded_strings'])
        s = _State(storage_cap=74752 + 64 + 1)
        scanner = _Scanner(s, b'{"a":0}')
        with self.assertRaises(_Reject):
            scanner.parse()
        self.assertEqual(0, scanner.members)
        self.assertEqual(0, s.storage_categories['members'])
        s = _State(work_cap=0)
        scanner = _Scanner(s, b'0')
        with self.assertRaises(_Reject):
            scanner.parse()
        self.assertEqual(0, scanner.pos)
        self.assertEqual(0, scanner.nodes)
        self.assertEqual(0, s.work_used)

    def test_each_guarded_growth_failure(self):
        data = b'{"a":["abc",0,{}],"b":null}'
        baseline = _State()
        calls = []
        original = baseline.reserve
        def record(category, units):
            calls.append((category, units))
            original(category, units)
        baseline.reserve = record
        parse(data, baseline)
        for target in range(len(calls)):
            s = _State()
            scanner = _Scanner(s, data)
            reserve = s.reserve
            count = 0
            snapshot = None
            def refuse(category, units):
                nonlocal count, snapshot
                if count == target:
                    snapshot = (scanner.nodes, scanner.members, scanner.characters,
                                scanner.pos, bytes(scanner.scratch), s.storage_used)
                    raise _Reject('E_RESOURCE')
                count += 1
                reserve(category, units)
            s.reserve = refuse
            with self.assertRaises(_Reject):
                scanner.parse()
            self.assertEqual(snapshot, (scanner.nodes, scanner.members, scanner.characters,
                                       scanner.pos, bytes(scanner.scratch), s.storage_used))

    def test_private_assumptions_and_fresh_state(self):
        for bad in ('0', bytearray(b'0'), None):
            self.reject(bad, 'E_API')
        self.assertEqual(0, _State().memo_entries)
        self.assertEqual(0, _State().raw_hash_used)
        self.assertEqual(0, _State().canonical_hash_used)
        s = _State()
        scanner = _Scanner(s, b'0')
        def stop(*args):
            raise KeyboardInterrupt
        s.checkpoint = stop
        with self.assertRaises(KeyboardInterrupt):
            scanner.parse()
        s = _State()
        scanner = _Scanner(s, b'0')
        s.reserve = lambda *args: (_ for _ in ()).throw(MemoryError())
        with self.assertRaises(MemoryError):
            scanner.parse()

    def test_bounded_fuzz_and_accounting(self):
        rng = random.Random(914)
        for unused in range(500):
            value = [rng.randrange(4294967296), ''.join(chr(rng.randrange(128)) for i in range(rng.randrange(40))), None, bool(rng.randrange(2))]
            data = wire(value)
            s = _State()
            self.assertEqual(value, plain(parse(data, s)))
            self.assertEqual(len(data), s.work_categories['wire_scanning'])
            self.assertEqual(sum(s.work_categories.values()), s.work_used)
            self.assertEqual(sum(s.storage_categories.values()), s.storage_used)
            self.assertLessEqual(s.max_checkpoint_gap, 1024)
            self.assertLessEqual(s.work_categories['duplicate_key_prefix'], 278560)
            mutated = bytearray(data)
            mutated[rng.randrange(len(mutated))] = rng.randrange(256)
            try:
                parse(bytes(mutated))
            except _Reject as error:
                self.assertIn(error.code, ('E_RESOURCE', 'E_JSON', 'E_ESCAPE', 'E_ENCODING', 'E_NUMBER_FORM', 'E_UINT'))


import hashlib
from pathlib import Path
from unittest import mock
import sdk_observation_v1 as observer


FIXTURES = Path(__file__).parent / 'fixtures' / 'sdk_observation_v1'


class PublicTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = (FIXTURES / 'whole-source.bin').read_bytes()
        cls.positive = (FIXTURES / 'positive.wire').read_bytes()
        cls.profile = json.loads(cls.positive)
        cls.results = {json.loads(path.read_bytes())['code']: path.read_bytes()
                       for path in FIXTURES.rglob('result-*.bytes')}
        cls.cases = json.loads((FIXTURES / 'fixtures.index.json').read_bytes())

    def call(self, data=None, source=None):
        return observer.observe_v1(self.positive if data is None else data,
                                   (('source', self.source if source is None else source),))

    def expect(self, code, data=None, source=None):
        result = self.call(data, source)
        self.assertEqual(self.results[code], result)
        parsed = json.loads(result)
        self.assertEqual('REFUSED', parsed['status'])
        self.assertEqual('REFUSED', parsed['admission'])
        self.assertEqual('REFUSED', parsed['readiness'])
        self.assertEqual('NOT_GRANTED', parsed['authority'])
        self.assertEqual('UNVERIFIED', parsed['proof'])
        self.assertEqual('NOT_EVALUATED', parsed['evaluation'])
        self.assertIsNone(parsed['actual_value'])
        self.assertIsNone(parsed['winner'])
        self.assertIsNone(parsed['runtime_pin'])
        self.assertFalse(parsed['eligible_for_FINAL'])
        return result

    def changed(self, change):
        value = json.loads(self.positive)
        change(value)
        return wire(value)

    def test_all_71_reviewed_public_witnesses(self):
        for case in self.cases:
            with self.subTest(case=case['id']):
                self.expect(case['expected_code'], (FIXTURES / case['wire']).read_bytes(),
                            (FIXTURES / case['buffer']).read_bytes())

    def test_parent_variants_canonical_bytes_digest_and_state(self):
        original = observer._Canonical.digest
        captures = []
        def digest(sink):
            value = original(sink)
            captures.append((bytes(memoryview(sink.buffer)[:sink.used]), value, sink.state))
            return value
        for name in ['positive.wire', 'unknown-parent.wire', 'omitted-parent.wire']:
            data = (FIXTURES / name).read_bytes()
            with mock.patch.object(observer._Canonical, 'digest', autospec=True, side_effect=digest):
                self.expect('E_OBSERVED', data)
            actual, computed, state = captures[-1]
            self.assertEqual(data, actual)
            self.assertEqual(hashlib.sha256(b'CM.SDK.OBSERVATION.1\0' + data).hexdigest(), computed)
            self.assertEqual(9362, state.raw_hash_used)
            self.assertEqual(len(data) + 21, state.canonical_hash_used)
            self.assertEqual(18, state.memo_entries)
            self.assertEqual(len(data), state.work_categories['canonical_emission'])
            self.assertGreater(state.work_categories['canonical_key_selection'], 0)
            self.assertEqual(sum(state.work_categories.values()), state.work_used)
            self.assertEqual(sum(state.storage_categories.values()), state.storage_used)
            self.assertLessEqual(state.work_used, 1088775)
            self.assertLessEqual(state.storage_used, 172480)
            self.assertLessEqual(state.max_checkpoint_gap, 1024)
            self.assertLessEqual(state.max_hash_chunk, 1024)
        self.assertEqual(3, len({id(item[2]) for item in captures}))

    def test_equivalent_order_escape_and_whitespace(self):
        def reverse(value):
            if type(value) is dict:
                return {key: reverse(value[key]) for key in reversed(value)}
            if type(value) is list:
                return [reverse(item) for item in value]
            return value
        self.expect('E_OBSERVED', wire(reverse(self.profile)))
        alias = bytes([34, 92]) + b'u0063ontract":'
        self.expect('E_OBSERVED', self.positive.replace(b'"contract":', alias, 1))
        self.expect('E_OBSERVED', b' \t\r\n' + wire(self.profile) + b' \n')

    def test_builtin_traps_refuse_before_methods(self):
        calls = []
        def trap(*args, **kwargs):
            calls.append('called')
            raise AssertionError('untrusted method invoked')
        class Trap:
            __len__ = __iter__ = __bool__ = __hash__ = __str__ = __repr__ = trap
        class Bytes(bytes):
            __len__ = __iter__ = __hash__ = trap
        class Tuple(tuple):
            __len__ = __iter__ = __hash__ = trap
        class String(str):
            __len__ = __iter__ = __hash__ = __eq__ = trap
        good = (('source', self.source),)
        cases = [
            (Trap(), good, False), (Bytes(self.positive), good, False),
            (bytearray(self.positive), good, False), (memoryview(self.positive), good, False),
            (self.positive, Trap(), False), (self.positive, Tuple(good), False),
            (self.positive, [good[0]], False), (self.positive, (Trap(),), False),
            (self.positive, (Tuple(good[0]),), False),
            (self.positive, ((Trap(), self.source),), False),
            (self.positive, ((String('source'), self.source),), False),
            (self.positive, (('source', Trap()),), False),
            (self.positive, (('source', Bytes(self.source)),), False),
            (self.positive, good, Trap()), (self.positive, good, 1),
        ]
        for index, args in enumerate(cases):
            with self.subTest(position=index):
                self.assertEqual(self.results['E_API'], observer.observe_v1(*args))
        self.assertEqual([], calls)
        self.assertEqual(self.results['E_BUFFER_ID'], observer.observe_v1(self.positive, (('x' * 100000, self.source),)))

    def test_entry_precedence(self):
        self.assertEqual(self.results['E_API'], observer.observe_v1('bad', (), True))
        self.assertEqual(self.results['E_CANCELLED'], observer.observe_v1(b'bad', (), True))
        self.assertEqual(self.results['E_BUFFER_COUNT'], observer.observe_v1(b'bad', ()))
        self.assertEqual(self.results['E_BUFFER_ID'], observer.observe_v1(b'bad', (('SOURCE', b''),)))
        self.assertEqual(self.results['E_BUFFER_SIZE'], observer.observe_v1(b'x' * 65537, (('source', b''),)))

    def test_resource_guards_precede_future_non_ascii_values(self):
        for whitespace in (b'', b' ', b'\t\r\n'):
            for token in (b'!', b'\xff', b'\xc3\xa9'):
                with self.subTest(whitespace=whitespace, token=token):
                    self.expect('E_RESOURCE', b'[' * 8 + whitespace + token + b']' * 8)
                    self.expect('E_RESOURCE', b'[' * 7 + b'{"k":' + whitespace + token + b'}' + b']' * 7)
                    self.expect('E_RESOURCE', b'[' + b'0,' * 32 + whitespace + token + b']')
            for token in (b'\xff', b'\xc3\xa9'):
                self.expect('E_ENCODING', b'[' * 7 + whitespace + token + b']' * 7)
                self.expect('E_ENCODING', b'[' + b'0,' * 31 + whitespace + token + b']')
            for count, code in ((512, 'E_ENCODING'), (513, 'E_RESOURCE')):
                data = wire([[None] * 32 for unused in range(15)] + [[None] * (count - 497)])
                prefix, suffix = data.rsplit(b'null', 1)
                self.expect(code, prefix + whitespace + b'\xff' + suffix)
        # Closing an empty container is not a new value token, even at depth8.
        self.expect('E_TYPE', b'[' * 8 + b' \t]' * 8)
        self.expect('E_ENCODING', b'[] \xff')
        self.expect('E_ENCODING', b'0 \xff')

    def test_shape_identity_coverage_binding_and_parent_precedence(self):
        checks = []
        def unknown_missing(p):
            del p['contract']; p['Z'] = 0; p['attribution']['rid'] = 'wrong'
        checks.append(('E_FIELD', unknown_missing))
        checks.append(('E_TYPE', lambda p: (p['row'].__setitem__('index', True), p['attribution'].__setitem__('rid', 'wrong'))))
        checks.append(('E_ATTRIBUTION', lambda p: (p['row'].__setitem__('conditions', []), p['attribution'].__setitem__('rid', 'wrong'))))
        checks.append(('E_GEOMETRY', lambda p: (p['bindings'][0].__setitem__('start', 4294967295), p['bindings'][0].__setitem__('sha256', '0' * 64))))
        checks.append(('E_SLOT', lambda p: (p['bindings'][0].__setitem__('id', 'wrong'), p['bindings'][0].__setitem__('start', 4294967295))))
        checks.append(('E_MISSING', lambda p: (p['bindings'][0].pop('id'), p['attribution'].__setitem__('rid', 'wrong'))))
        checks.append(('E_SPAN_DIGEST', lambda p: (p['bindings'][0].__setitem__('sha256', '0' * 64), p['parent_context'].__setitem__('state', 'wrong'))))
        for code, change in checks:
            with self.subTest(code=code):
                self.expect(code, self.changed(change))
        bad_source = bytes([self.source[0] ^ 1]) + self.source[1:]
        data = self.changed(lambda p: p['bindings'][0].__setitem__('start', 4294967295))
        self.expect('E_SOURCE_DIGEST', data, bad_source)
        self.expect('E_DUPLICATE', b'{"Z":0,"\\u005a":1}')

    def test_ascii_canonical_controls(self):
        value = ''.join(chr(i) for i in range(32)) + '"\\/\x7f'
        sink = observer._Canonical(_State())
        sink.value(value)
        expected = b'"' + b''.join(('\\u%04x' % i).encode('ascii') for i in range(32)) + b'\\"\\\\/\x7f"'
        self.assertEqual(expected, bytes(memoryview(sink.buffer)[:sink.used]))
        self.assertEqual(hashlib.sha256(b'CM.SDK.OBSERVATION.1\0' + expected).hexdigest(), sink.digest())

    def test_empty_key_selection_has_work_in_both_passes(self):
        for category in ['shape_key_selection', 'canonical_key_selection']:
            state = _State(); obj = _Object(); obj.items = [('', 0)]
            observer._order_items(obj, state, category)
            self.assertGreater(state.work_categories[category], 0)

    def test_computed_memo_zero_remaining_hit_and_miss(self):
        original = observer._hashlib.sha256
        calls = []
        def create(*args, **kwargs):
            calls.append('hash')
            return original(*args, **kwargs)
        state = _State(); memo = observer._HashMemo(state, self.source)
        with mock.patch.object(observer._hashlib, 'sha256', side_effect=create):
            for key in (observer._WHOLE_KEY,) + observer._BIND_KEYS:
                memo.digest(key)
            self.assertEqual(18, len(calls))
            self.assertEqual(9362, state.raw_hash_used)
            before_storage = state.storage_used
            with self.assertRaises(_Reject) as wrong:
                observer._assert_range_digest('0' * 64, memo, observer._BIND_KEYS[0], state)
            self.assertEqual('E_SPAN_DIGEST', wrong.exception.code)
            fresh = next(('source', i, i + 1, 'sha256') for i in range(3969)
                         if ('source', i, i + 1, 'sha256') not in memo.cache)
            with self.assertRaises(_Reject) as exhausted:
                memo.digest(fresh)
            self.assertEqual('E_RESOURCE', exhausted.exception.code)
            self.assertEqual(before_storage, state.storage_used)
            self.assertEqual(18, len(calls))
            self.assertEqual(18, state.memo_entries)

    def test_actual_hash_chunk_boundaries(self):
        original = observer._hashlib.sha256
        for size in [1023, 1024, 1025]:
            lengths = []
            class Hash:
                def __init__(self): self.value = original()
                def update(self, data): lengths.append(len(data)); self.value.update(data)
                def hexdigest(self): return self.value.hexdigest()
            state = _State(); memo = observer._HashMemo(state, self.source)
            with mock.patch.object(observer._hashlib, 'sha256', side_effect=Hash):
                got = memo.digest(('source', 0, size, 'sha256'))
            self.assertEqual(original(self.source[:size]).hexdigest(), got)
            self.assertEqual([size] if size <= 1024 else [1024, 1], lengths)
            self.assertLessEqual(state.max_hash_chunk, 1024)
            self.assertLessEqual(state.max_checkpoint_gap, 1024)

    def test_reservations_fail_closed_and_fresh_call_recovers(self):
        original = _State.reserve
        events = []
        def record(state, category, amount):
            events.append((category, amount)); return original(state, category, amount)
        with mock.patch.object(_State, 'reserve', record):
            self.expect('E_OBSERVED')
        positions = set()
        for category in sorted({item[0] for item in events}):
            indexes = [i + 1 for i, item in enumerate(events) if item[0] == category]
            positions.update([indexes[0], indexes[len(indexes) // 2], indexes[-1]])
        for target in sorted(positions):
            for failure, code in [(MemoryError, 'E_MEMORY'), (lambda: _Reject('E_RESOURCE'), 'E_RESOURCE')]:
                count = [0]
                def fail(state, category, amount):
                    count[0] += 1
                    if count[0] == target: raise failure()
                    return original(state, category, amount)
                with self.subTest(reservation=target, code=code):
                    with mock.patch.object(_State, 'reserve', fail): self.expect(code)
                    self.assertEqual(target, count[0])
                    self.expect('E_OBSERVED')

    def test_checkpoint_interruptions_and_final_publication(self):
        original = _State.checkpoint
        calls = [0]
        def record(state): calls[0] += 1; return original(state)
        with mock.patch.object(_State, 'checkpoint', record): self.expect('E_OBSERVED')
        total = calls[0]
        for target in sorted({1, 2, total // 2, total}):
            calls[0] = 0
            def interrupt(state):
                calls[0] += 1
                if calls[0] == target: raise KeyboardInterrupt('MUST_NOT_ECHO')
                return original(state)
            with mock.patch.object(_State, 'checkpoint', interrupt): self.expect('E_CANCELLED')
            self.assertEqual(target, calls[0])
        self.expect('E_OBSERVED')

    def test_internal_and_hash_failures_never_echo(self):
        for failure, code in [(RuntimeError('MUST_NOT_ECHO'), 'E_INTERNAL'),
                              (MemoryError('MUST_NOT_ECHO'), 'E_MEMORY'),
                              (KeyboardInterrupt('MUST_NOT_ECHO'), 'E_CANCELLED'),
                              (_Reject('MUST_NOT_ECHO'), 'E_INTERNAL')]:
            with mock.patch.object(observer, '_identity', side_effect=failure):
                result = self.expect(code)
                self.assertNotIn(b'MUST_NOT_ECHO', result)
        with mock.patch.object(observer._hashlib, 'sha256', side_effect=MemoryError('MUST_NOT_ECHO')):
            self.expect('E_MEMORY')
        self.expect('E_OBSERVED')

    def test_emergency_publication_bypasses_failed_result_lookup(self):
        for failure, code in [(MemoryError('MUST_NOT_ECHO'), 'E_MEMORY'),
                              (KeyboardInterrupt('MUST_NOT_ECHO'), 'E_CANCELLED'),
                              (RuntimeError('MUST_NOT_ECHO'), 'E_INTERNAL')]:
            with mock.patch.object(observer, '_result', side_effect=failure):
                result = observer.observe_v1('wrong exact type', ())
            self.assertEqual(self.results[code], result)

    def test_fixed_reservation_precedes_counter_table_allocation(self):
        import inspect
        actual = []
        real_dict = dict
        class CounterFactory:
            @staticmethod
            def fromkeys(keys, value):
                state = inspect.currentframe().f_back.f_locals['self']
                actual.append(state.storage_used)
                return real_dict.fromkeys(keys, value)
        with mock.patch.object(observer, 'dict', CounterFactory, create=True):
            self.expect('E_OBSERVED')
        self.assertTrue(actual)
        self.assertTrue(all(value >= 74752 for value in actual))

    def test_api_has_no_python_file_environment_or_socket_calls(self):
        with mock.patch('builtins.open', side_effect=AssertionError('I/O')):
            with mock.patch('os.open', side_effect=AssertionError('I/O')):
                with mock.patch('os.getenv', side_effect=AssertionError('environment')):
                    with mock.patch('socket.socket', side_effect=AssertionError('socket')):
                        result = self.call()
        self.assertEqual(self.results['E_OBSERVED'], result)

    def test_every_fixed_result_and_bounded_public_fuzz(self):
        self.assertEqual(31, len(self.results))
        for code, expected in self.results.items():
            self.assertEqual(expected, observer._result(code))
            self.assertLessEqual(len(expected), 512)
        rng = random.Random(20261130)
        allowed = set(self.results.values())
        for unused in range(1000):
            data = bytes(rng.randrange(256) for _ in range(rng.randrange(250)))
            self.assertIn(self.call(data), allowed)
        self.expect('E_OBSERVED')


if __name__ == '__main__':
    unittest.main()
