"""Private memory-only consistency check. No source or runtime qualification."""

import hashlib as _hashlib
import re as _re
import time as _time

_POLICY_SHA256 = "f41e15f0a35b6f87552e7712fbd60e510779a78f4dce076c8884e0b35e8a3f2c"
_SCHEMA_SHA256 = "ed5a3bf2f10f0d6ec062491997d1cf2c375150fa57628ec7c4e7b14818e1712c"
_SCHEMA = {'ASCII': {'pattern': '[ -~]{0,512}', 'type': 'str'},
 'ArtifactRef': {'closed': True,
                 'fields': {'buffer_id': 'ID',
                            'kind': {'const': 'ArtifactRef', 'exact_type': 'str'},
                            'length': 'UInt',
                            'sha256': 'Digest'},
                 'required': ['kind', 'buffer_id', 'sha256', 'length'],
                 'type': 'dict'},
 'Candidate': {'closed': True,
               'fields': {'branch': {'enum': ['When', 'Otherwise'], 'type': 'str'},
                          'choose_context': 'Span',
                          'conditions': {'items': 'ConditionRef',
                                         'max': 4,
                                         'min': 1,
                                         'type': 'list'},
                          'declaration': 'DeclarationRef',
                          'duplicate_group': 'ID',
                          'text': 'SyntaxRef'},
               'required': ['declaration',
                            'conditions',
                            'text',
                            'branch',
                            'choose_context',
                            'duplicate_group'],
               'type': 'dict'},
 'ConditionRef': {'closed': True,
                  'fields': {'placement': {'enum': ['SELF', 'ANCESTOR_BEFORE_ELEMENT'],
                                           'type': 'str'},
                             'syntax': 'SyntaxRef'},
                  'required': ['placement', 'syntax'],
                  'type': 'dict'},
 'DeclarationRef': {'closed': True,
                    'fields': {'context_sha256': 'Digest',
                               'context_span': 'Span',
                               'id': 'ID',
                               'kind': {'enum': ['OccurrenceRef', 'CandidateDeclarationRef'],
                                        'type': 'str'},
                               'location': 'Location',
                               'occurrence_id': 'ID',
                               'rid': 'RID',
                               'source_id': 'ID'},
                    'required': ['kind',
                                 'id',
                                 'source_id',
                                 'rid',
                                 'occurrence_id',
                                 'location',
                                 'context_span',
                                 'context_sha256'],
                    'type': 'dict'},
 'Digest': {'pattern': '[0-9a-f]{64}', 'type': 'str'},
 'Envelope': {'closed': True,
              'fields': {'candidates': {'items': 'Candidate', 'max': 2, 'min': 2, 'type': 'list'},
                         'carriers': {'items': 'UnverifiedCarrierRef',
                                      'max': 1,
                                      'min': 1,
                                      'type': 'list'},
                         'evidence': {'items': 'EvidenceNode', 'max': 4, 'min': 1, 'type': 'list'},
                         'kind': {'const': 'cm-source-reference-v2', 'exact_type': 'str'},
                         'occurrence': 'DeclarationRef',
                         'opaque_expression': 'SyntaxRef',
                         'policy_sha256': {'const': 'f41e15f0a35b6f87552e7712fbd60e510779a78f4dce076c8884e0b35e8a3f2c',
                                           'exact_type': 'str'},
                         'producer_receipt': 'Null',
                         'producer_registry': 'Null',
                         'scope': {'const': 'SYNTHETIC_ONLY', 'exact_type': 'str'},
                         'source': 'SourceRef',
                         'source_edges': {'items': 'SourceEdge',
                                          'max': 4,
                                          'min': 0,
                                          'type': 'list'},
                         'state': 'State',
                         'verifier_registry': {'items': 'ID', 'max': 0, 'min': 0, 'type': 'list'}},
              'required': ['kind',
                           'policy_sha256',
                           'scope',
                           'source',
                           'occurrence',
                           'candidates',
                           'opaque_expression',
                           'source_edges',
                           'carriers',
                           'evidence',
                           'producer_registry',
                           'verifier_registry',
                           'producer_receipt',
                           'state'],
              'type': 'dict'},
 'EvidenceNode': {'closed': True,
                  'fields': {'artifact': 'ArtifactRef',
                             'id': 'ID',
                             'prerequisites': {'items': 'ID', 'max': 4, 'min': 0, 'type': 'list'}},
                  'required': ['id', 'artifact', 'prerequisites'],
                  'type': 'dict'},
 'ID': {'pattern': '[A-Za-z0-9._:/-]{1,64}', 'type': 'str'},
 'Location': {'closed': True,
              'fields': {'element_path': {'items': 'UInt', 'max': 8, 'min': 1, 'type': 'list'},
                         'namespace': 'ASCII',
                         'raw_element_sha256': 'Digest',
                         'span': 'Span'},
              'required': ['namespace', 'element_path', 'span', 'raw_element_sha256'],
              'type': 'dict'},
 'Null': {'const': None, 'exact_type': 'NoneType'},
 'RID': {'enum': ['synthetic-rid'], 'type': 'str'},
 'Result': {'closed': True,
            'fields': {'code': {'enum': ['OK_STATIC',
                                         'API_TYPE',
                                         'INPUT_CAP',
                                         'JSON_CAP',
                                         'STRING',
                                         'DUPLICATE_KEY',
                                         'INTEGER',
                                         'SYNTAX',
                                         'FIELDS',
                                         'TYPE',
                                         'CONST',
                                         'NARROW_SCOPE',
                                         'ID_BINDING',
                                         'ARTIFACT',
                                         'RAW_BINDING',
                                         'REFERENCE',
                                         'EVIDENCE_CYCLE',
                                         'REFERENCE_CAP',
                                         'CANONICAL_CAP',
                                         'WORK',
                                         'DEADLINE',
                                         'INTERNAL_ERROR',
                                         'HASH_CAP'],
                                'type': 'str'},
                       'state': 'State',
                       'status': {'enum': ['STATIC_REFERENCES_UNQUALIFIED_ONLY', 'REFUSED'],
                                  'type': 'str'}},
            'required': ['status', 'code', 'state'],
            'type': 'dict'},
 'SourceEdge': {'closed': True,
                'fields': {'from_id': 'ID', 'syntax': 'SyntaxRef', 'to_id': 'ID'},
                'required': ['from_id', 'to_id', 'syntax'],
                'type': 'dict'},
 'SourceRef': {'closed': True,
               'fields': {'identity_claim': {'const': 'FIXTURE_SUPPLIED', 'exact_type': 'str'},
                          'kind': {'const': 'SourceRef', 'exact_type': 'str'},
                          'provenance': {'const': 'UNVERIFIED', 'exact_type': 'str'},
                          'rid': 'RID',
                          'source_artifact': 'ArtifactRef',
                          'source_id': 'ID'},
               'required': ['kind',
                            'source_id',
                            'rid',
                            'source_artifact',
                            'identity_claim',
                            'provenance'],
               'type': 'dict'},
 'Span': {'closed': True,
          'fields': {'end': 'UInt', 'start': 'UInt'},
          'required': ['start', 'end'],
          'type': 'dict'},
 'State': {'closed': True,
           'fields': {'actual_value': {'const': None, 'exact_type': 'NoneType'},
                      'admission': {'const': 'REFUSED', 'exact_type': 'str'},
                      'authority': {'const': 'NOT_GRANTED', 'exact_type': 'str'},
                      'evaluation': {'const': 'NOT_EVALUATED', 'exact_type': 'str'},
                      'proof': {'const': 'UNVERIFIED', 'exact_type': 'str'},
                      'readiness': {'const': 'REFUSED', 'exact_type': 'str'},
                      'runtime_pin': {'const': None, 'exact_type': 'NoneType'},
                      'winner': {'const': None, 'exact_type': 'NoneType'}},
           'required': ['actual_value',
                        'winner',
                        'evaluation',
                        'proof',
                        'authority',
                        'admission',
                        'readiness',
                        'runtime_pin'],
           'type': 'dict'},
 'SyntaxRef': {'closed': True,
               'fields': {'classification': {'enum': ['OPAQUE', 'UNEVALUATED'], 'type': 'str'},
                          'owner_id': 'ID',
                          'raw_sha256': 'Digest',
                          'role': {'enum': ['ProjectExpression',
                                            'ConditionReference',
                                            'SdkResolverAttribute',
                                            'CandidateTextReference',
                                            'CandidateConditionReference'],
                                   'type': 'str'},
                          'span': 'Span'},
               'required': ['owner_id', 'role', 'span', 'raw_sha256', 'classification'],
               'type': 'dict'},
 'UInt': {'max': 2147483647, 'min': 0, 'type': 'int'},
 'UnverifiedCarrierRef': {'closed': True,
                          'fields': {'artifact': 'ArtifactRef',
                                     'authority': {'const': 'NOT_GRANTED', 'exact_type': 'str'},
                                     'declared_role': {'enum': ['source-set-ledger',
                                                                'caller-global-profile',
                                                                'resolver-profile',
                                                                'sdk-intrinsic-candidate',
                                                                'sandbox-evidence'],
                                                       'type': 'str'},
                                     'kind': {'const': 'UnverifiedCarrierRef', 'exact_type': 'str'},
                                     'producer': 'Null',
                                     'proof': {'const': 'UNVERIFIED', 'exact_type': 'str'},
                                     'verifier': 'Null'},
                          'required': ['kind',
                                       'artifact',
                                       'declared_role',
                                       'producer',
                                       'verifier',
                                       'proof',
                                       'authority'],
                          'type': 'dict'}}
_SCHEMA_METADATA = {'format': 'normative-closed-type-algebra-v2',
 'result_root': 'Result',
 'root': 'Envelope',
 'rule': 'No implicit optional fields, coercions, subclasses, annotations, extensions or '
         'executable schema hooks; every const has exact_type; named definitions are references '
         'into this closed document.'}
_POLICY = {'PR44_policy_unchanged': '0d2f27181b7f2166d2b5192f86331d4769a03993970320c600637e404dc2621a',
 'canonical': 'recursive ASCII key sort; no whitespace/newline; shortest decimal integers; quote '
              'and backslash escaped with backslash; other printable ASCII literal; arrays retain '
              'order and duplicates; constants lowercase; no normalization/casefold/XML decoding',
 'caps': {'array_items': 8,
          'buffer_bytes': 8192,
          'buffer_count': 4,
          'buffers_total_bytes': 16384,
          'canonical_bytes': 16384,
          'cooperative_deadline_ms': 250,
          'decoded_string_bytes': 512,
          'decoded_strings_total_bytes': 8192,
          'envelope_bytes': 16384,
          'evidence_depth': 4,
          'evidence_edges': 4,
          'evidence_nodes': 4,
          'hash_chunk_bytes': 1024,
          'hash_memo_entries': 32,
          'hash_total_bytes': 65536,
          'input_total_bytes': 32768,
          'integer_digits': 10,
          'integer_max': 2147483647,
          'json_depth': 10,
          'json_nodes': 512,
          'object_members': 24,
          'output_bytes': 2048,
          'reference_visits': 64,
          'references': 32,
          'work_units': 262144},
 'condition_claims': 'ConditionRef placement SELF or ANCESTOR_BEFORE_ELEMENT; geometry only; no '
                     'XML/provenance authentication; source-edge condition syntax must match an '
                     'existing claim',
 'empty_candidate_text': 'Whole-request NARROW_SCOPE for candidate.text start==end after closed '
                         'shape and fixed state/policy, before generic nonempty span/hash checks; '
                         'no partial candidates or adjacent-byte invention',
 'grammar': 'ASCII wire; RFC8259 structure subset; printable decoded ASCII only; escapes '
            'quote/backslash or u00HH for 20..7e only; no solidus escape; whitespace SP HT CR LF; '
            'strict uint32lex<=2147483647; null true false; no '
            'floats/exponents/signs/leading-zero/BOM/nonASCII',
 'kind': 'cm-source-reference-policy-v2',
 'lexical_codes': 'Malformed numeric lexeme including 01/sign/float/exponent/overflow -> INTEGER; '
                  'bool in UInt -> TYPE; unknown field -> FIELDS before its value; schema-specific '
                  'smaller array bound -> NARROW_SCOPE, generic8 bound first on ties -> JSON_CAP',
 'phase_order': ['API_BOUNDS',
                 'SCHEMA_LEXICAL',
                 'POLICY_STATE_NARROW_EMPTY',
                 'IDENTITY_AND_SPAN_GEOMETRY',
                 'ARTIFACT_LENGTH_AND_GRAPH_PRESCAN',
                 'REFERENCE_COUNTS',
                 'HASH_AND_BOUNDED_CANONICAL',
                 'EVIDENCE_WALK',
                 'FINAL_BUDGET_RESULT'],
 'producer_registry': None,
 'receipt': None,
 'scope': 'SYNTHETIC_SINGLE_OCCURRENCE_TWO_CANDIDATES_ONE_OPAQUE_EXPRESSION',
 'state': {'actual_value': None,
           'admission': 'REFUSED',
           'authority': 'NOT_GRANTED',
           'evaluation': 'NOT_EVALUATED',
           'proof': 'UNVERIFIED',
           'readiness': 'REFUSED',
           'runtime_pin': None,
           'winner': None},
 'typed_reference_count': 'SourceRef + DeclarationRef + SyntaxRef + ArtifactRef + '
                          'UnverifiedCarrierRef + evidence prerequisite ID occurrence; '
                          'ConditionRef is a placement wrapper, not an additional lookup/reference',
 'verifier_registry': []}
_CAPS = _POLICY['caps']
_STATE = _POLICY['state']


class _Refusal(Exception):
    pass


def _require(ok, code):
    if not ok:
        raise _Refusal(code)


class _Budget:
    def __init__(self):
        self.started = _time.monotonic()
        self.work = 0
        self.hashed = 0

    def charge(self, count=1):
        _require(_time.monotonic() - self.started < 0.250, 'DEADLINE')
        _require(count <= 262144 - self.work, 'WORK')
        self.work += count

    def digest(self, data, start=0, end=None):
        if end is None:
            end = len(data)
        size = end - start
        self.charge()
        _require(size <= 65536 - self.hashed, 'HASH_CAP')
        self.hashed += size
        digest = _hashlib.sha256()
        for offset in range(start, end, 1024):
            stop = min(offset + 1024, end)
            self.charge(stop - offset)
            digest.update(data[offset:stop])
        self.charge()
        return digest.hexdigest()


class _Parser:
    """Schema-directed ASCII parser; every growth is reserved before append."""

    def __init__(self, wire, budget):
        self.wire = wire
        self.budget = budget
        self.pos = 0
        self.nodes = 0
        self.strings = 0

    def peek(self):
        self.budget.charge()
        ch = self.wire[self.pos] if self.pos < len(self.wire) else -1
        _require(ch < 128, 'SYNTAX')
        return ch

    def take(self):
        ch = self.peek()
        _require(ch >= 0, 'SYNTAX')
        self.budget.charge()
        self.pos += 1
        return ch

    def space(self):
        while self.peek() in (32, 9, 10, 13):
            self.take()

    def expect(self, ch):
        _require(self.take() == ch, 'SYNTAX')

    def string(self):
        self.expect(34)
        chars = []
        while True:
            ch = self.take()
            if ch == 34:
                return ''.join(chars)
            if ch == 92:
                ch = self.take()
                if ch == 117:
                    value = 0
                    for _ in range(4):
                        h = self.take()
                        _require(h in b'0123456789abcdefABCDEF', 'STRING')
                        value = value * 16 + int(chr(h), 16)
                    ch = value
                else:
                    _require(ch in (34, 92), 'STRING')
            _require(32 <= ch <= 126, 'STRING')
            self.budget.charge()
            _require(len(chars) < 512 and self.strings < 8192, 'JSON_CAP')
            self.strings += 1
            chars.append(chr(ch))

    def value(self, schema, depth=1):
        self.space()
        self.budget.charge(2)
        if type(schema) is str:
            schema = _SCHEMA[schema]
        self.budget.charge()
        _require(self.nodes < 512 and depth <= 10, 'JSON_CAP')
        self.nodes += 1
        kind = schema.get('type', schema.get('exact_type'))
        token = self.peek()
        if kind == 'dict':
            _require(token == 123, 'TYPE')
            self.take()
            result = {}
            self.space()
            if self.peek() != 125:
                while True:
                    self.space()
                    _require(self.peek() == 34, 'SYNTAX')
                    key = self.string()
                    self.budget.charge(2)
                    _require(key not in result, 'DUPLICATE_KEY')
                    _require(key in schema['fields'], 'FIELDS')
                    _require(len(result) < 24, 'JSON_CAP')
                    self.space()
                    self.expect(58)
                    child = self.value(schema['fields'][key], depth + 1)
                    self.budget.charge()
                    result[key] = child
                    self.space()
                    if self.peek() != 44:
                        break
                    self.take()
            self.expect(125)
            self.budget.charge(len(schema['fields']))
            _require(len(result) == len(schema['fields']), 'FIELDS')
            return result
        if kind == 'list':
            _require(token == 91, 'TYPE')
            self.take()
            result = []
            self.space()
            if self.peek() != 93:
                while True:
                    self.budget.charge()
                    _require(len(result) < 8, 'JSON_CAP')
                    _require(len(result) < schema['max'], 'NARROW_SCOPE')
                    result.append(self.value(schema['items'], depth + 1))
                    self.space()
                    if self.peek() != 44:
                        break
                    self.take()
            self.expect(93)
            _require(len(result) >= schema['min'], 'NARROW_SCOPE')
            return result
        if kind == 'str':
            _require(token == 34, 'TYPE')
            result = self.string()
            if 'pattern' in schema:
                self.budget.charge(len(result))
                _require(_re.fullmatch(schema['pattern'], result) is not None, 'STRING')
        elif kind == 'int':
            _require(token not in (116, 102, 110, 34, 123, 91), 'TYPE')
            _require(48 <= token <= 57, 'INTEGER')
            result = 0
            digits = 0
            first = token
            while 48 <= self.peek() <= 57:
                digit = self.peek() - 48
                self.budget.charge()
                _require(digits < 10 and (digits == 0 or first != 48), 'INTEGER')
                _require(result <= (2147483647 - digit) // 10, 'INTEGER')
                result = result * 10 + digit
                digits += 1
                self.take()
            _require(self.peek() not in (46, 69, 101, 43, 45), 'INTEGER')
        elif kind == 'NoneType':
            _require(token == 110, 'TYPE')
            for ch in b'null':
                self.expect(ch)
            result = None
        else:
            raise _Refusal('TYPE')
        self.budget.charge()
        if 'const' in schema:
            _require(result == schema['const'], 'CONST')
        if 'enum' in schema:
            _require(result in schema['enum'], 'CONST')
        return result


def _canonical(value, budget, limit=16384):
    sink = bytearray()

    def emit(data):
        budget.charge(len(data))
        _require(len(data) <= limit - len(sink), 'CANONICAL_CAP')
        sink.extend(data)

    def walk(item):
        budget.charge()
        if type(item) is dict:
            emit(b'{')
            budget.charge(len(item))
            for index, key in enumerate(sorted(item)):
                if index:
                    emit(b',')
                walk(key)
                emit(b':')
                budget.charge()
                walk(item[key])
            emit(b'}')
        elif type(item) is list:
            emit(b'[')
            for index, child in enumerate(item):
                if index:
                    emit(b',')
                walk(child)
            emit(b']')
        elif type(item) is str:
            emit(b'"')
            for ch in item:
                emit(('\\' + ch if ch in '\\"' else ch).encode('ascii'))
            emit(b'"')
        elif item is None:
            emit(b'null')
        else:
            emit(str(item).encode('ascii'))
    walk(value)
    return sink


def _api(envelope, supplied, budget):
    _require(type(envelope) is bytes and type(supplied) is tuple, 'API_TYPE')
    budget.charge()
    _require(len(supplied) <= 4 and len(envelope) <= 16384, 'INPUT_CAP')
    total = 0
    buffers = {}
    for entry in supplied:
        budget.charge(4)
        _require(type(entry) is tuple and len(entry) == 2, 'API_TYPE')
        key, data = entry
        _require(type(key) is str and type(data) is bytes, 'API_TYPE')
        _require(len(key) <= 64, 'INPUT_CAP')
        budget.charge(len(key))
        _require(_re.fullmatch('[A-Za-z0-9._:/-]{1,64}', key) is not None, 'ID_BINDING')
        _require(len(data) <= 8192 and len(data) <= 16384 - total, 'INPUT_CAP')
        total += len(data)
        _require(key not in buffers, 'ID_BINDING')
        buffers[key] = data
    _require(len(envelope) <= 32768 - total, 'INPUT_CAP')
    return buffers


def _validate(e, buffers, budget):
    # All maps and memo tables belong to this invocation only.
    budget.charge(14)
    source = e['source']
    sid, rid = source['source_id'], source['rid']
    occurrence = e['occurrence']
    oid = occurrence['id']
    candidates = e['candidates']
    for candidate in candidates:
        budget.charge()
        text = candidate['text']['span']
        _require(text['start'] != text['end'], 'NARROW_SCOPE')
    budget.charge(4)
    source_buffer = buffers.get(source['source_artifact']['buffer_id'])
    _require(source_buffer is not None, 'ARTIFACT')
    size = len(source_buffer)
    ranges = []
    refs = 0

    def ref(count=1):
        nonlocal refs
        budget.charge(count)
        _require(count <= 32 - refs, 'REFERENCE_CAP')
        refs += count

    def span(value):
        budget.charge(2)
        _require(0 <= value['start'] < value['end'] <= size, 'RAW_BINDING')

    def encloses(outer, inner):
        budget.charge(2)
        _require(outer['start'] <= inner['start'] and inner['end'] <= outer['end'],
                 'RAW_BINDING')

    def declaration(d, tag):
        budget.charge(7)
        _require(d['kind'] == tag and d['source_id'] == sid and d['rid'] == rid
                 and d['occurrence_id'] == oid, 'ID_BINDING')
        location = d['location']
        _require(location['element_path'][0] == 0, 'ID_BINDING')
        span(d['context_span'])
        span(location['span'])
        encloses(d['context_span'], location['span'])
        budget.charge(2)
        ranges.append((d['context_span'], d['context_sha256']))
        ranges.append((location['span'], location['raw_element_sha256']))

    declaration(occurrence, 'OccurrenceRef')
    ids = {}
    locations = set()
    for c in candidates:
        d = c['declaration']
        declaration(d, 'CandidateDeclarationRef')
        budget.charge(6)
        _require(d['id'] != oid and d['id'] not in ids, 'ID_BINDING')
        loc = (d['location']['namespace'], tuple(d['location']['element_path']))
        _require(loc not in locations, 'ID_BINDING')
        locations.add(loc)
        budget.charge(3)
        ids[d['id']] = c
        span(c['choose_context'])
        encloses(d['context_span'], c['choose_context'])
        encloses(c['choose_context'], d['location']['span'])
    budget.charge(2)
    _require(candidates[0]['duplicate_group'] == candidates[1]['duplicate_group'], 'ID_BINDING')

    def syntax(s, owner, role, context):
        budget.charge(4)
        _require(s['owner_id'] == owner and s['role'] == role, 'RAW_BINDING')
        span(s['span'])
        encloses(context, s['span'])
        budget.charge(3)
        ranges.append((s['span'], s['raw_sha256']))

    expression = e['opaque_expression']
    syntax(expression, oid, 'ProjectExpression', occurrence['location']['span'])
    _require(expression['classification'] == 'OPAQUE', 'RAW_BINDING')
    for c in candidates:
        d = c['declaration']
        for condition in c['conditions']:
            s = condition['syntax']
            syntax(s, d['id'], 'CandidateConditionReference', d['context_span'])
            if condition['placement'] == 'SELF':
                encloses(d['location']['span'], s['span'])
            else:
                budget.charge()
                _require(s['span']['end'] <= d['location']['span']['start'], 'RAW_BINDING')
        syntax(c['text'], d['id'], 'CandidateTextReference', d['location']['span'])
    for edge in e['source_edges']:
        budget.charge(4)
        _require(edge['from_id'] in ids and edge['to_id'] in ids, 'REFERENCE')
        c = ids[edge['from_id']]
        s = edge['syntax']
        budget.charge(1 + len(c['conditions']))
        _require(s == c['text'] or any(s == x['syntax'] for x in c['conditions']), 'RAW_BINDING')
        budget.charge(3)
        ranges.append((s['span'], s['raw_sha256']))

    artifacts = [source['source_artifact'], e['carriers'][0]['artifact']]
    nodes = e['evidence']
    artifacts.extend(node['artifact'] for node in nodes)
    asserted = {}
    for artifact in artifacts:
        budget.charge(4)
        key = artifact['buffer_id']
        _require(key in buffers and artifact['length'] == len(buffers[key]), 'ARTIFACT')
        binding = (artifact['length'], artifact['sha256'])
        _require(key not in asserted or asserted[key] == binding, 'ARTIFACT')
        asserted[key] = binding
    budget.charge(len(buffers))
    _require(len(asserted) == len(buffers), 'ARTIFACT')
    budget.charge(len(nodes))
    _require(len(nodes) <= 4, 'REFERENCE_CAP')
    node_ids = set()
    edges = 0
    for node in nodes:
        budget.charge(4)
        _require(node['id'] not in node_ids, 'ID_BINDING')
        prereqs = node['prerequisites']
        budget.charge(len(prereqs))
        _require(len(set(prereqs)) == len(prereqs), 'REFERENCE')
        _require(len(prereqs) <= 4 - edges, 'REFERENCE_CAP')
        edges += len(prereqs)
        node_ids.add(node['id'])
    # No adjacency dictionary is grown until the entire edge prescan passes.
    graph = {}
    for node in nodes:
        budget.charge(3)
        graph[node['id']] = node['prerequisites']
    for prereqs in graph.values():
        for target in prereqs:
            budget.charge()
            _require(target in graph, 'REFERENCE')
    ref(1 + 3 + len(ranges) - 6 + len(artifacts) + 1 + edges)
    whole = {}
    memo = {}
    for key, data in buffers.items():
        budget.charge(2)
        _require(len(whole) + len(memo) < 32, 'HASH_CAP')
        digest = budget.digest(data)
        _require(digest == asserted[key][1], 'ARTIFACT')
        whole[key] = digest
    for region, expected in ranges:
        key = (source['source_artifact']['buffer_id'], region['start'], region['end'], 'sha256')
        budget.charge(3)
        if key not in memo:
            _require(len(whole) + len(memo) < 32, 'HASH_CAP')
            digest = budget.digest(source_buffer, region['start'], region['end'])
            memo[key] = digest
        _require(memo[key] == expected, 'RAW_BINDING')
    canonical = _canonical(e, budget)
    budget.digest(canonical)
    active = set()
    completed = {}
    visits = 0

    def walk(node, prefix):
        nonlocal visits
        budget.charge(4)
        _require(visits < 64, 'REFERENCE_CAP')
        visits += 1
        _require(node not in active, 'EVIDENCE_CYCLE')
        if node in completed:
            _require(prefix + completed[node] - 1 <= 4, 'REFERENCE_CAP')
            return completed[node]
        _require(prefix <= 4, 'REFERENCE_CAP')
        active.add(node)
        height = 1
        for target in graph[node]:
            height = max(height, 1 + walk(target, prefix + 1))
        budget.charge(2)
        active.remove(node)
        completed[node] = height
        return height
    for node in graph:
        walk(node, 1)


def _result(code):
    return {'status': 'STATIC_REFERENCES_UNQUALIFIED_ONLY' if code == 'OK_STATIC' else 'REFUSED',
            'code': code, 'state': dict(_STATE)}


def check(envelope_bytes: bytes, supplied: tuple[tuple[str, bytes], ...], /) -> dict:
    """Return only a closed unqualified result; inputs are inert caller-owned bytes.

    MemoryError and process/cancellation exceptions can yield no result. Cooperative
    accounting provides no hard CPU, memory, scheduling or deadline guarantee.
    """
    try:
        budget = _Budget()
        budget.charge()
        buffers = _api(envelope_bytes, supplied, budget)
        parser = _Parser(envelope_bytes, budget)
        envelope = parser.value('Envelope')
        parser.space()
        _require(parser.pos == len(envelope_bytes), 'SYNTAX')
        _validate(envelope, buffers, budget)
        result = _result('OK_STATIC')
        _canonical(result, budget, 2048)
        budget.charge()
        return result
    except _Refusal as error:
        return _result(error.args[0])
    except MemoryError:
        raise
    except Exception:
        return _result('INTERNAL_ERROR')
