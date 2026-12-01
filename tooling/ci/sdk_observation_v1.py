"""Private bounded metadata scanner. Logical units are not physical heap bounds.

The unused observer returns only fixed REFUSED results. Source buffers never enter the scanner.
Scanner errors are detected on demand; future bytes are never prevalidated.
"""


class _Reject(Exception):
    def __init__(self, code):
        self.code = code
        super().__init__(code)


class _Object:
    __slots__ = ('items', 'spec', 'missing_optional')

    def __init__(self):
        self.items = []
        self.spec = None
        self.missing_optional = False


_WORK = ('shape_key_selection', 'canonical_key_selection', 'duplicate_key_prefix',
         'other_text_constant_comparisons', 'wire_scanning',
         'decoded_character_emission', 'node_member_stack_typed_bookkeeping',
         'raw_and_canonical_hashing', 'canonical_emission', 'memo')
_STORAGE = ('fixed', 'nodes', 'members', 'decoded_strings', 'typed_views',
            'memo_entries', 'canonical_sink')
_BOOK = 'node_member_stack_typed_bookkeeping'


class _State:
    def __init__(self, work_cap=2000000, storage_cap=1048576,
                 raw_hash_cap=9362, canonical_hash_cap=16405, reserve_fixed=True):
        for cap in (work_cap, storage_cap, raw_hash_cap, canonical_hash_cap):
            if type(cap) is not int or cap < 0:
                raise _Reject('E_RESOURCE')
        fixed = 74752 if reserve_fixed else 0
        if fixed > storage_cap:
            raise _Reject('E_RESOURCE')
        # Reserve the fixed bootstrap before allocating either counter table.
        self.work_cap = work_cap
        self.storage_cap = storage_cap
        self.raw_hash_cap = raw_hash_cap
        self.canonical_hash_cap = canonical_hash_cap
        self.work_used = 0
        self.storage_used = fixed
        self.raw_hash_used = self.canonical_hash_used = 0
        self.memo_entries = self.hash_chunks = self.max_hash_chunk = 0
        self.checkpoint_count = self.last_checkpoint = self.max_checkpoint_gap = 0
        self.work_categories = dict.fromkeys(_WORK, 0)
        self.storage_categories = dict.fromkeys(_STORAGE, 0)
        self.storage_categories['fixed'] = fixed
        self.checkpoint()

    def checkpoint(self):
        gap = self.work_used - self.last_checkpoint
        self.max_checkpoint_gap = max(self.max_checkpoint_gap, gap)
        self.last_checkpoint = self.work_used
        self.checkpoint_count += 1

    def debit(self, category, amount=1):
        if (category not in self.work_categories or type(amount) is not int
                or amount < 0 or amount > self.work_cap - self.work_used):
            raise _Reject('E_RESOURCE')
        # Splitting a large private debit also preserves the logical interval.
        remaining = amount
        while remaining:
            step = min(remaining, 1024 - (self.work_used - self.last_checkpoint))
            self.work_used += step
            self.work_categories[category] += step
            remaining -= step
            if self.work_used - self.last_checkpoint == 1024:
                self.checkpoint()

    def reserve(self, category, units):
        if (category not in self.storage_categories or type(units) is not int
                or units < 0 or units > self.storage_cap - self.storage_used):
            raise _Reject('E_RESOURCE')
        self.storage_used += units
        self.storage_categories[category] += units


class _Scanner:
    def __init__(self, state, wire):
        if type(wire) is not bytes:
            raise _Reject('E_API')
        if len(wire) > 65536:
            raise _Reject('E_WIRE_SIZE')
        # Kernel-only zero-fixed states may not bypass the scratch reservation.
        if state.storage_categories['fixed'] < 74752:
            state.reserve('fixed', 74752 - state.storage_categories['fixed'])
        self.state = state
        self.wire = wire
        self.pos = self.nodes = self.members = self.characters = 0
        self.scratch = bytearray(4096)
        self.view = memoryview(self.scratch)

    def _peek(self):
        if self.pos == len(self.wire):
            return -1
        c = self.wire[self.pos]
        if c > 127:
            raise _Reject('E_ENCODING')
        return c

    def _take(self):
        c = self._peek()
        if c < 0:
            raise _Reject('E_JSON')
        self.state.debit('wire_scanning')
        self.pos += 1
        return c

    def _space(self):
        # Look only for known ASCII whitespace. Validating the future token
        # here would precede the value-depth/node and array-length guards.
        while self.pos < len(self.wire) and self.wire[self.pos] in (32, 9, 13, 10):
            self._take()

    def parse(self):
        self.state.checkpoint()
        self._space()
        value = self._value(1)
        self._space()
        if self._peek() != -1:
            raise _Reject('E_JSON')
        self.state.checkpoint()
        return value

    def _string(self):
        self._take()  # opening quote checked by caller
        size = 0
        while True:
            c = self._peek()
            if c == 34:
                self._take()
                # Decode the bounded view directly: no temporary list/join/copy.
                return str(self.view[:size], 'ascii')
            if c < 32:
                raise _Reject('E_JSON')
            if c == 92:
                self._take()
                c = self._take()
                if c == 117:
                    c = 0
                    for unused in range(4):
                        h = self._take()
                        if 48 <= h <= 57:
                            digit = h - 48
                        elif 65 <= h <= 70:
                            digit = h - 55
                        elif 97 <= h <= 102:
                            digit = h - 87
                        else:
                            raise _Reject('E_ESCAPE')
                        c = c * 16 + digit
                    if c > 127:
                        raise _Reject('E_ESCAPE')
                elif c in (34, 92, 47):
                    pass
                elif c in (98, 102, 110, 114, 116):
                    c = (8, 12, 10, 13, 9)[(98, 102, 110, 114, 116).index(c)]
                else:
                    raise _Reject('E_ESCAPE')
            else:
                # Character limits guard before consuming the offending literal.
                if size >= 4096 or self.characters >= 16384:
                    raise _Reject('E_RESOURCE')
                c = self._take()
            if size >= 4096 or self.characters >= 16384:
                raise _Reject('E_RESOURCE')
            self.state.reserve('decoded_strings', 1)
            self.state.debit('decoded_character_emission')
            self.scratch[size] = c
            size += 1
            self.characters += 1

    def _duplicate(self, obj, key):
        for previous, unused in obj.items:
            self.state.debit('duplicate_key_prefix')  # candidate visit, even empty
            equal = True
            for i in range(min(len(previous), len(key))):
                self.state.debit('duplicate_key_prefix')
                if previous[i] != key[i]:
                    equal = False
                    break
            self.state.debit('duplicate_key_prefix')  # conclusion, even prefix
            if equal and len(previous) == len(key):
                raise _Reject('E_DUPLICATE')

    def _value(self, depth):
        if depth > 8 or self.nodes >= 512:
            raise _Reject('E_RESOURCE')
        self.state.reserve('nodes', 64)
        self.state.debit(_BOOK, 2)  # value and stack push
        self.nodes += 1
        value = self._body(depth)
        self.state.debit(_BOOK)  # stack pop (fixed eight-frame reservation)
        return value

    def _body(self, depth):
        c = self._peek()
        if c == 34:
            return self._string()
        if c in (123, 91):
            self._take()
            obj = _Object() if c == 123 else []
            close = 125 if c == 123 else 93
            self._space()
            # An empty-container terminator is not a value. All other bytes
            # remain unvalidated until the next key/value's own guards run.
            if self.pos < len(self.wire) and self.wire[self.pos] == close:
                self._take()
                return obj
            while True:
                if c == 123:
                    if self._peek() != 34:
                        raise _Reject('E_JSON')
                    key = self._string()
                    self._duplicate(obj, key)
                    if len(obj.items) >= 16 or self.members >= 256:
                        raise _Reject('E_RESOURCE')
                    self.state.reserve('members', 64)
                    self.state.debit(_BOOK)
                    self.members += 1
                    self._space()
                    if self._take() != 58:
                        raise _Reject('E_JSON')
                    self._space()
                    value = self._value(depth + 1)
                    obj.items.append((key, value))
                else:
                    if len(obj) >= 32:
                        raise _Reject('E_RESOURCE')
                    value = self._value(depth + 1)
                    obj.append(value)
                self._space()
                delimiter = self._take()
                if delimiter == close:
                    return obj
                if delimiter != 44:
                    raise _Reject('E_JSON')
                self._space()
        if c in (116, 102, 110):
            literal, value = ((b'true', True) if c == 116 else
                              (b'false', False) if c == 102 else (b'null', None))
            for expected in literal:
                if self._take() != expected:
                    raise _Reject('E_JSON')
            return value
        if c in (45, 46, 43, 78, 73):
            raise _Reject('E_NUMBER_FORM')
        if 48 <= c <= 57:
            value = self._take() - 48
            while True:
                c = self._peek()
                if c in (46, 101, 69):
                    raise _Reject('E_NUMBER_FORM')
                if not 48 <= c <= 57:
                    return value
                if value == 0:
                    raise _Reject('E_JSON')
                digit = c - 48
                if value > (4294967295 - digit) // 10:
                    raise _Reject('E_UINT')
                self._take()
                value = value * 10 + digit
        raise _Reject('E_JSON')


# Immutable fixed-profile data; generated from the independently reviewed fixture.
_PROFILE_SPEC = ('O',
 ('assignments',
  'attribution',
  'bindings',
  'completeness',
  'contract',
  'groups',
  'parent_context',
  'profile',
  'row',
  'scope',
  'source'),
 (('A',
   (('O',
     ('claimed_position', 'conditions', 'element', 'id', 'name', 'source_order', 'value'),
     (('S', '0/4/0'),
      ('A',
       (('O',
         ('binding', 'owner', 'placement'),
         (('S', 'assignment0.Condition'), ('S', 'assignment0'), ('S', 'SELF')),
         (-1,
          ((98,
            (-1,
             ((105,
               (-1,
                ((110,
                  (-1, ((100, (-1, ((105, (-1, ((110, (-1, ((103, (0, ())),))),))),))),))),))),))),
           (111, (-1, ((119, (-1, ((110, (-1, ((101, (-1, ((114, (1, ())),))),))),))),))),
           (112,
            (-1,
             ((108,
               (-1,
                ((97,
                  (-1,
                   ((99,
                     (-1,
                      ((101,
                        (-1,
                         ((109,
                           (-1,
                            ((101,
                              (-1, ((110, (-1, ((116, (2, ())),))),))),))),))),))),))),))),))))),
         -1),),
       True),
      ('S', 'assignment0.element'),
      ('S', 'bfddc391401010cada1d3844e6cd80a84f14d2e0745d8ea580955453fafa5bd8'),
      ('S', 'ImportDirectoryBuildTargets'),
      ('I', 9),
      ('S', 'assignment0.value')),
     (-1,
      ((99,
        (-1,
         ((108,
           (-1,
            ((97,
              (-1,
               ((105,
                 (-1,
                  ((109,
                    (-1,
                     ((101,
                       (-1,
                        ((100,
                          (-1,
                           ((95,
                             (-1,
                              ((112,
                                (-1,
                                 ((111,
                                   (-1,
                                    ((115,
                                      (-1,
                                       ((105,
                                         (-1,
                                          ((116,
                                            (-1,
                                             ((105,
                                               (-1,
                                                ((111,
                                                  (-1,
                                                   ((110,
                                                     (0,
                                                      ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
          (111,
           (-1,
            ((110,
              (-1,
               ((100,
                 (-1,
                  ((105,
                    (-1,
                     ((116,
                       (-1,
                        ((105,
                          (-1,
                           ((111,
                             (-1, ((110, (-1, ((115, (1, ())),))),))),))),))),))),))),))),)))))),
       (101,
        (-1,
         ((108,
           (-1,
            ((101, (-1, ((109, (-1, ((101, (-1, ((110, (-1, ((116, (2, ())),))),))),))),))),))),))),
       (105, (-1, ((100, (3, ())),))),
       (110, (-1, ((97, (-1, ((109, (-1, ((101, (4, ())),))),))),))),
       (115,
        (-1,
         ((111,
           (-1,
            ((117,
              (-1,
               ((114,
                 (-1,
                  ((99,
                    (-1,
                     ((101,
                       (-1,
                        ((95,
                          (-1,
                           ((111,
                             (-1,
                              ((114,
                                (-1,
                                 ((100,
                                   (-1,
                                    ((101,
                                      (-1,
                                       ((114, (5, ())),))),))),))),))),))),))),))),))),))),))),))),
       (118, (-1, ((97, (-1, ((108, (-1, ((117, (-1, ((101, (6, ())),))),))),))),))))),
     -1),
    ('O',
     ('claimed_position', 'conditions', 'element', 'id', 'name', 'source_order', 'value'),
     (('S', '0/5/2'),
      ('A',
       (('O',
         ('binding', 'owner', 'placement'),
         (('S', 'parent1.condition'), ('S', 'parent1'), ('S', 'ANCESTOR')),
         (-1,
          ((98,
            (-1,
             ((105,
               (-1,
                ((110,
                  (-1, ((100, (-1, ((105, (-1, ((110, (-1, ((103, (0, ())),))),))),))),))),))),))),
           (111, (-1, ((119, (-1, ((110, (-1, ((101, (-1, ((114, (1, ())),))),))),))),))),
           (112,
            (-1,
             ((108,
               (-1,
                ((97,
                  (-1,
                   ((99,
                     (-1,
                      ((101,
                        (-1,
                         ((109,
                           (-1,
                            ((101,
                              (-1, ((110, (-1, ((116, (2, ())),))),))),))),))),))),))),))),))))),
         -1),
        ('O',
         ('binding', 'owner', 'placement'),
         (('S', 'assignment1.Condition'), ('S', 'assignment1'), ('S', 'SELF')),
         (-1,
          ((98,
            (-1,
             ((105,
               (-1,
                ((110,
                  (-1, ((100, (-1, ((105, (-1, ((110, (-1, ((103, (0, ())),))),))),))),))),))),))),
           (111, (-1, ((119, (-1, ((110, (-1, ((101, (-1, ((114, (1, ())),))),))),))),))),
           (112,
            (-1,
             ((108,
               (-1,
                ((97,
                  (-1,
                   ((99,
                     (-1,
                      ((101,
                        (-1,
                         ((109,
                           (-1,
                            ((101,
                              (-1, ((110, (-1, ((116, (2, ())),))),))),))),))),))),))),))),))))),
         -1)),
       True),
      ('S', 'assignment1.element'),
      ('S', 'ce12f1d63b84369d44ef6eda139424b1c4adba21df8dfa06542d5aa752774150'),
      ('S', 'DirectoryBuildTargetsPath'),
      ('I', 13),
      ('S', 'assignment1.value')),
     (-1,
      ((99,
        (-1,
         ((108,
           (-1,
            ((97,
              (-1,
               ((105,
                 (-1,
                  ((109,
                    (-1,
                     ((101,
                       (-1,
                        ((100,
                          (-1,
                           ((95,
                             (-1,
                              ((112,
                                (-1,
                                 ((111,
                                   (-1,
                                    ((115,
                                      (-1,
                                       ((105,
                                         (-1,
                                          ((116,
                                            (-1,
                                             ((105,
                                               (-1,
                                                ((111,
                                                  (-1,
                                                   ((110,
                                                     (0,
                                                      ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
          (111,
           (-1,
            ((110,
              (-1,
               ((100,
                 (-1,
                  ((105,
                    (-1,
                     ((116,
                       (-1,
                        ((105,
                          (-1,
                           ((111,
                             (-1, ((110, (-1, ((115, (1, ())),))),))),))),))),))),))),))),)))))),
       (101,
        (-1,
         ((108,
           (-1,
            ((101, (-1, ((109, (-1, ((101, (-1, ((110, (-1, ((116, (2, ())),))),))),))),))),))),))),
       (105, (-1, ((100, (3, ())),))),
       (110, (-1, ((97, (-1, ((109, (-1, ((101, (4, ())),))),))),))),
       (115,
        (-1,
         ((111,
           (-1,
            ((117,
              (-1,
               ((114,
                 (-1,
                  ((99,
                    (-1,
                     ((101,
                       (-1,
                        ((95,
                          (-1,
                           ((111,
                             (-1,
                              ((114,
                                (-1,
                                 ((100,
                                   (-1,
                                    ((101,
                                      (-1,
                                       ((114, (5, ())),))),))),))),))),))),))),))),))),))),))),))),
       (118, (-1, ((97, (-1, ((108, (-1, ((117, (-1, ((101, (6, ())),))),))),))),))))),
     -1)),
   False),
  ('O',
   ('actual_member',
    'archive_bytes',
    'archive_sha256',
    'member',
    'packet',
    'packet_manifest_sha256',
    'rid',
    'state'),
   (('S', './sdk/10.0.404/Microsoft.Common.targets'),
    ('I', 243138887),
    ('S', 'c0610757a818fde4b960d27a0ac421f273068a05dc5ec7abafc01dbf84e9cb4d'),
    ('S', 'sdk/10.0.404/Microsoft.Common.targets'),
    ('S', 'n2-f2-static-graph-author-20261130-sol-11900493'),
    ('S', '06b83b65c5eb93a96d432f35695a5335fd52366945eaee13697b0f17515f83e2'),
    ('S', 'linux-x64'),
    ('S', 'UNVERIFIED')),
   (-1,
    ((97,
      (-1,
       ((99,
         (-1,
          ((116,
            (-1,
             ((117,
               (-1,
                ((97,
                  (-1,
                   ((108,
                     (-1,
                      ((95,
                        (-1,
                         ((109,
                           (-1,
                            ((101,
                              (-1,
                               ((109,
                                 (-1,
                                  ((98,
                                    (-1,
                                     ((101,
                                       (-1,
                                        ((114, (0, ())),))),))),))),))),))),))),))),))),))),))),))),
        (114,
         (-1,
          ((99,
            (-1,
             ((104,
               (-1,
                ((105,
                  (-1,
                   ((118,
                     (-1,
                      ((101,
                        (-1,
                         ((95,
                           (-1,
                            ((98,
                              (-1,
                               ((121, (-1, ((116, (-1, ((101, (-1, ((115, (1, ())),))),))),))),))),
                             (115,
                              (-1,
                               ((104,
                                 (-1,
                                  ((97,
                                    (-1,
                                     ((50,
                                       (-1,
                                        ((53,
                                          (-1,
                                           ((54,
                                             (2,
                                              ())),))),))),))),))),)))))),))),))),))),))),))),)))))),
     (109, (-1, ((101, (-1, ((109, (-1, ((98, (-1, ((101, (-1, ((114, (3, ())),))),))),))),))),))),
     (112,
      (-1,
       ((97,
         (-1,
          ((99,
            (-1,
             ((107,
               (-1,
                ((101,
                  (-1,
                   ((116,
                     (4,
                      ((95,
                        (-1,
                         ((109,
                           (-1,
                            ((97,
                              (-1,
                               ((110,
                                 (-1,
                                  ((105,
                                    (-1,
                                     ((102,
                                       (-1,
                                        ((101,
                                          (-1,
                                           ((115,
                                             (-1,
                                              ((116,
                                                (-1,
                                                 ((95,
                                                   (-1,
                                                    ((115,
                                                      (-1,
                                                       ((104,
                                                         (-1,
                                                          ((97,
                                                            (-1,
                                                             ((50,
                                                               (-1,
                                                                ((53,
                                                                  (-1,
                                                                   ((54,
                                                                     (5,
                                                                      ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
     (114, (-1, ((105, (-1, ((100, (6, ())),))),))),
     (115, (-1, ((116, (-1, ((97, (-1, ((116, (-1, ((101, (7, ())),))),))),))),))))),
   -1),
  ('A',
   (('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3968),
      ('S', 'root.context'),
      ('S', 'c258fbc42f89c2d14f4f0130db91919099775a05c3cf4b236ffe0ad227a3fbbc'),
      ('I', 730),
      ('S',
       '<Project DefaultTargets="Build">\n'
       '\n'
       '  <PropertyGroup>\n'
       '    '
       '<CommonTargetsPath>$(MSBuildToolsPath)\\Microsoft.Common.CurrentVersion.targets</CommonTargetsPath>\n'
       '  </PropertyGroup>\n'
       '\n'
       '  <Import Project="$(CommonTargetsPath)" />\n'
       '\n'
       '  <!--\n'
       '      Prepare to import project extensions which usually come from packages.  Package '
       'management systems will create a file at:\n'
       '          '
       '$(MSBuildProjectExtensionsPath)\\$(MSBuildProjectFile).<SomethingUnique>.targets\n'
       '\n'
       '        Each package management system should use a unique moniker to avoid collisions.  '
       'It is a wild-card import so the package\n'
       '        management system can write out multiple files but the order of the import is '
       'alphabetic because MSBuild sorts the list.\n'
       '  -->\n'
       '  <PropertyGroup>\n'
       '    <!--\n'
       "        Don't import project extensions during restore because NuGet restore generates "
       'them.  Importing them during restore will embed\n'
       "        the pre-restore files in the binary log and then NuGet won't be able to embed the "
       'generated one after restore.  If some other\n'
       '        project extension mechanism wants to import project extensions during restore, '
       'they need to explicitly set ImportProjectExtensionTargets\n'
       '    -->\n'
       '    <ImportProjectExtensionTargets Condition="$([MSBuild]::AreFeaturesEnabled(\'17.10\')) '
       "And '$(ImportProjectExtensionTargets)' == '' And '$(MSBuildIsRestoring)' == "
       '\'true\'">false</ImportProjectExtensionTargets>\n'
       '    \n'
       '    <ImportProjectExtensionTargets Condition="\'$(ImportProjectExtensionTargets)\' == '
       '\'\'">true</ImportProjectExtensionTargets>\n'
       '  </PropertyGroup>\n'
       '\n'
       '  <Import Project="$(MSBuildProjectExtensionsPath)$(MSBuildProjectFile).*.targets" '
       'Condition="\'$(ImportProjectExtensionTargets)\' == \'true\' and '
       'exists(\'$(MSBuildProjectExtensionsPath)\')" />\n'
       '\n'
       '  <PropertyGroup>\n'
       '    <ImportDirectoryBuildTargets Condition="\'$(ImportDirectoryBuildTargets)\' == '
       '\'\'">true</ImportDirectoryBuildTargets>\n'
       '  </PropertyGroup>\n'
       '\n'
       '  <!--\n'
       '      Determine the path to the directory build targets file if the user did not disable '
       '$(ImportDirectoryBuildTargets) and\n'
       '      they did not already specify an absolute path to use via '
       '$(DirectoryBuildTargetsPath)\n'
       '  -->\n'
       '  <PropertyGroup Condition="\'$(ImportDirectoryBuildTargets)\' == \'true\' and '
       '\'$(DirectoryBuildTargetsPath)\' == \'\'">\n'
       '    <_DirectoryBuildTargetsFile Condition="\'$(_DirectoryBuildTargetsFile)\' == '
       '\'\'">Directory.Build.targets</_DirectoryBuildTargetsFile>\n'
       '    <_DirectoryBuildTargetsBasePath Condition="\'$(_DirectoryBuildTargetsBasePath)\' == '
       '\'\'">$([MSBuild]::GetDirectoryNameOfFileAbove($(MSBuildProjectDirectory), '
       "'$(_DirectoryBuildTargetsFile)'))</_DirectoryBuildTargetsBasePath>\n"
       '    <DirectoryBuildTargetsPath Condition="\'$(_DirectoryBuildTargetsBasePath)\' != \'\' '
       "and '$(_DirectoryBuildTargetsFile)' != "
       '\'\'">$([System.IO.Path]::Combine(\'$(_DirectoryBuildTargetsBasePath)\', '
       "'$(_DirectoryBuildTargetsFile)'))</DirectoryBuildTargetsPath>\n"
       '  </PropertyGroup>\n'
       '\n'
       '  <Import Project="$(CustomBeforeDirectoryBuildTargets)" '
       'Condition="\'$(CustomBeforeDirectoryBuildTargets)\' != \'\'" />\n'
       '\n'
       '  <Import Project="$(DirectoryBuildTargetsPath)" '
       'Condition="\'$(ImportDirectoryBuildTargets)\' == \'true\' and '
       'exists(\'$(DirectoryBuildTargetsPath)\')"/>\n'
       '\n'
       '  <Import Project="$(CustomAfterDirectoryBuildTargets)" '
       'Condition="\'$(CustomAfterDirectoryBuildTargets)\' != \'\'" />\n'
       '\n'
       '</Project>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3840),
      ('S', 'occurrence.element'),
      ('S', 'a5c7f47b063491b31a91f04ebaaeab5f232ba79c633ff2aeb059524c72440d2a'),
      ('I', 3694),
      ('S',
       '<Import Project="$(DirectoryBuildTargetsPath)" '
       'Condition="\'$(ImportDirectoryBuildTargets)\' == \'true\' and '
       'exists(\'$(DirectoryBuildTargetsPath)\')"/>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3840),
      ('S', 'occurrence.opening'),
      ('S', 'a5c7f47b063491b31a91f04ebaaeab5f232ba79c633ff2aeb059524c72440d2a'),
      ('I', 3694),
      ('S',
       '<Import Project="$(DirectoryBuildTargetsPath)" '
       'Condition="\'$(ImportDirectoryBuildTargets)\' == \'true\' and '
       'exists(\'$(DirectoryBuildTargetsPath)\')"/>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3837),
      ('S', 'occurrence.Condition'),
      ('S', '015744d8f3ab45a2ce54ca446d97098dde83e5575bd8b95f11f2ff6968392a72'),
      ('I', 3752),
      ('S',
       "'$(ImportDirectoryBuildTargets)' == 'true' and exists('$(DirectoryBuildTargetsPath)')")),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3739),
      ('S', 'occurrence.Project'),
      ('S', '9442265115e154e3f17214f26ac38382b2bd178875d67375e5783942f0ecdca1'),
      ('I', 3711),
      ('S', '$(DirectoryBuildTargetsPath)')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2575),
      ('S', 'assignment0.element'),
      ('S', '26175a57c80c9bda298ddc2486827855369bf8e04e7848d6469880b2e491e924'),
      ('I', 2461),
      ('S',
       '<ImportDirectoryBuildTargets Condition="\'$(ImportDirectoryBuildTargets)\' == '
       '\'\'">true</ImportDirectoryBuildTargets>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2541),
      ('S', 'assignment0.opening'),
      ('S', '005716d9d816df667531f8fb0d5cf34449d48a6fb6105734ddf8aa77d300279f'),
      ('I', 2461),
      ('S',
       '<ImportDirectoryBuildTargets Condition="\'$(ImportDirectoryBuildTargets)\' == \'\'">')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2539),
      ('S', 'assignment0.Condition'),
      ('S', '3c41363248fc5f337feb90c40e631821925b59f1faa76b871ea9369551be0a6b'),
      ('I', 2501),
      ('S', "'$(ImportDirectoryBuildTargets)' == ''")),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2545),
      ('S', 'assignment0.value'),
      ('S', 'b5bea41b6c623f7c09f1bf24dcae58ebab3c0cdd90ad966bc43a45b44867e12b'),
      ('I', 2541),
      ('S', 'true')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3553),
      ('S', 'assignment1.element'),
      ('S', 'a533d6f2fe38d4d875729cafd0150cb8b2d1e96073519217434a89c428033714'),
      ('I', 3304),
      ('S',
       '<DirectoryBuildTargetsPath Condition="\'$(_DirectoryBuildTargetsBasePath)\' != \'\' and '
       "'$(_DirectoryBuildTargetsFile)' != "
       '\'\'">$([System.IO.Path]::Combine(\'$(_DirectoryBuildTargetsBasePath)\', '
       "'$(_DirectoryBuildTargetsFile)'))</DirectoryBuildTargetsPath>")),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3427),
      ('S', 'assignment1.opening'),
      ('S', '8971bc003d57d5deaae9596cf39c5002c68c66d30cb5340f1b8daefb1ed5a438'),
      ('I', 3304),
      ('S',
       '<DirectoryBuildTargetsPath Condition="\'$(_DirectoryBuildTargetsBasePath)\' != \'\' and '
       '\'$(_DirectoryBuildTargetsFile)\' != \'\'">')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3425),
      ('S', 'assignment1.Condition'),
      ('S', '68a65c93c42fe12aabad7936f0ad0093336d5e07c7ee63dc1ce50f66ecae8fad'),
      ('I', 3342),
      ('S', "'$(_DirectoryBuildTargetsBasePath)' != '' and '$(_DirectoryBuildTargetsFile)' != ''")),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3525),
      ('S', 'assignment1.value'),
      ('S', '19827027d5be754dd29682346edeb25a61a0d404a04ec0cfa7253e926490079f'),
      ('I', 3427),
      ('S',
       "$([System.IO.Path]::Combine('$(_DirectoryBuildTargetsBasePath)', "
       "'$(_DirectoryBuildTargetsFile)'))")),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2594),
      ('S', 'parent0.context'),
      ('S', '88e2135d8172f3260f0a37b553478999029bd04f6cfc47a98a5a872bbd100d20'),
      ('I', 2441),
      ('S',
       '<PropertyGroup>\n'
       '    <ImportDirectoryBuildTargets Condition="\'$(ImportDirectoryBuildTargets)\' == '
       '\'\'">true</ImportDirectoryBuildTargets>\n'
       '  </PropertyGroup>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2456),
      ('S', 'parent0.opening'),
      ('S', '052fbdff8212782c6bd905b5e58e81dcaf91d8041800d56248ccbc52a244a3c5'),
      ('I', 2441),
      ('S', '<PropertyGroup>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 3572),
      ('S', 'parent1.context'),
      ('S', '358e6501c2ba65ee3abecde06c20ddfa33ae4ac1edadeb55bbcaae51d6d12804'),
      ('I', 2827),
      ('S',
       '<PropertyGroup Condition="\'$(ImportDirectoryBuildTargets)\' == \'true\' and '
       '\'$(DirectoryBuildTargetsPath)\' == \'\'">\n'
       '    <_DirectoryBuildTargetsFile Condition="\'$(_DirectoryBuildTargetsFile)\' == '
       '\'\'">Directory.Build.targets</_DirectoryBuildTargetsFile>\n'
       '    <_DirectoryBuildTargetsBasePath Condition="\'$(_DirectoryBuildTargetsBasePath)\' == '
       '\'\'">$([MSBuild]::GetDirectoryNameOfFileAbove($(MSBuildProjectDirectory), '
       "'$(_DirectoryBuildTargetsFile)'))</_DirectoryBuildTargetsBasePath>\n"
       '    <DirectoryBuildTargetsPath Condition="\'$(_DirectoryBuildTargetsBasePath)\' != \'\' '
       "and '$(_DirectoryBuildTargetsFile)' != "
       '\'\'">$([System.IO.Path]::Combine(\'$(_DirectoryBuildTargetsBasePath)\', '
       "'$(_DirectoryBuildTargetsFile)'))</DirectoryBuildTargetsPath>\n"
       '  </PropertyGroup>')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2938),
      ('S', 'parent1.opening'),
      ('S', '106ab615ec3d6503ab7cddf0790e8ae801dd1ac68020c6b723c9de776514a76f'),
      ('I', 2827),
      ('S',
       '<PropertyGroup Condition="\'$(ImportDirectoryBuildTargets)\' == \'true\' and '
       '\'$(DirectoryBuildTargetsPath)\' == \'\'">')),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1),
    ('O',
     ('buffer', 'end', 'id', 'sha256', 'start', 'text'),
     (('S', 'source'),
      ('I', 2936),
      ('S', 'parent1.condition'),
      ('S', '52ff8d80089e8cf1d3ada00a99e74b8bf8e89dc6ba60191df88b007d4b157345'),
      ('I', 2853),
      ('S', "'$(ImportDirectoryBuildTargets)' == 'true' and '$(DirectoryBuildTargetsPath)' == ''")),
     (-1,
      ((98,
        (-1, ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),))),
       (101, (-1, ((110, (-1, ((100, (1, ())),))),))),
       (105, (-1, ((100, (2, ())),))),
       (115,
        (-1,
         ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (3, ())),))),))),))),))),
          (116, (-1, ((97, (-1, ((114, (-1, ((116, (4, ())),))),))),)))))),
       (116, (-1, ((101, (-1, ((120, (-1, ((116, (5, ())),))),))),))))),
     -1)),
   False),
  ('S', 'NOT_CLAIMED'),
  ('S', 'CM.SDK.OBSERVATION.1'),
  ('A',
   (('O',
     ('assignment_id', 'completeness', 'name'),
     (('S', 'bfddc391401010cada1d3844e6cd80a84f14d2e0745d8ea580955453fafa5bd8'),
      ('S', 'NOT_CLAIMED'),
      ('S', 'ImportDirectoryBuildTargets')),
     (-1,
      ((97,
        (-1,
         ((115,
           (-1,
            ((115,
              (-1,
               ((105,
                 (-1,
                  ((103,
                    (-1,
                     ((110,
                       (-1,
                        ((109,
                          (-1,
                           ((101,
                             (-1,
                              ((110,
                                (-1,
                                 ((116,
                                   (-1,
                                    ((95,
                                      (-1,
                                       ((105,
                                         (-1,
                                          ((100,
                                            (0,
                                             ())),))),))),))),))),))),))),))),))),))),))),))),))),
       (99,
        (-1,
         ((111,
           (-1,
            ((109,
              (-1,
               ((112,
                 (-1,
                  ((108,
                    (-1,
                     ((101,
                       (-1,
                        ((116,
                          (-1,
                           ((101,
                             (-1,
                              ((110,
                                (-1,
                                 ((101,
                                   (-1,
                                    ((115,
                                      (-1,
                                       ((115, (1, ())),))),))),))),))),))),))),))),))),))),))),))),
       (110, (-1, ((97, (-1, ((109, (-1, ((101, (2, ())),))),))),))))),
     -1),
    ('O',
     ('assignment_id', 'completeness', 'name'),
     (('S', 'ce12f1d63b84369d44ef6eda139424b1c4adba21df8dfa06542d5aa752774150'),
      ('S', 'NOT_CLAIMED'),
      ('S', 'DirectoryBuildTargetsPath')),
     (-1,
      ((97,
        (-1,
         ((115,
           (-1,
            ((115,
              (-1,
               ((105,
                 (-1,
                  ((103,
                    (-1,
                     ((110,
                       (-1,
                        ((109,
                          (-1,
                           ((101,
                             (-1,
                              ((110,
                                (-1,
                                 ((116,
                                   (-1,
                                    ((95,
                                      (-1,
                                       ((105,
                                         (-1,
                                          ((100,
                                            (0,
                                             ())),))),))),))),))),))),))),))),))),))),))),))),))),
       (99,
        (-1,
         ((111,
           (-1,
            ((109,
              (-1,
               ((112,
                 (-1,
                  ((108,
                    (-1,
                     ((101,
                       (-1,
                        ((116,
                          (-1,
                           ((101,
                             (-1,
                              ((110,
                                (-1,
                                 ((101,
                                   (-1,
                                    ((115,
                                      (-1,
                                       ((115, (1, ())),))),))),))),))),))),))),))),))),))),))),))),
       (110, (-1, ((97, (-1, ((109, (-1, ((101, (2, ())),))),))),))))),
     -1)),
   False),
  ('O',
   ('assignment_parents', 'occurrence_parent', 'parents', 'root', 'state'),
   (('A', (('S', 'parent0'), ('S', 'parent1')), False),
    ('S', 'root.context'),
    ('A',
     (('O',
       ('claimed_position', 'context', 'opening', 'owner'),
       (('S', '0/4'), ('S', 'parent0.context'), ('S', 'parent0.opening'), ('S', 'parent0')),
       (-1,
        ((99,
          (-1,
           ((108,
             (-1,
              ((97,
                (-1,
                 ((105,
                   (-1,
                    ((109,
                      (-1,
                       ((101,
                         (-1,
                          ((100,
                            (-1,
                             ((95,
                               (-1,
                                ((112,
                                  (-1,
                                   ((111,
                                     (-1,
                                      ((115,
                                        (-1,
                                         ((105,
                                           (-1,
                                            ((116,
                                              (-1,
                                               ((105,
                                                 (-1,
                                                  ((111,
                                                    (-1,
                                                     ((110,
                                                       (0,
                                                        ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
            (111,
             (-1,
              ((110,
                (-1, ((116, (-1, ((101, (-1, ((120, (-1, ((116, (1, ())),))),))),))),))),)))))),
         (111,
          (-1,
           ((112,
             (-1,
              ((101, (-1, ((110, (-1, ((105, (-1, ((110, (-1, ((103, (2, ())),))),))),))),))),))),
            (119, (-1, ((110, (-1, ((101, (-1, ((114, (3, ())),))),))),)))))))),
       -1),
      ('O',
       ('claimed_position', 'context', 'opening', 'owner'),
       (('S', '0/5'), ('S', 'parent1.context'), ('S', 'parent1.opening'), ('S', 'parent1')),
       (-1,
        ((99,
          (-1,
           ((108,
             (-1,
              ((97,
                (-1,
                 ((105,
                   (-1,
                    ((109,
                      (-1,
                       ((101,
                         (-1,
                          ((100,
                            (-1,
                             ((95,
                               (-1,
                                ((112,
                                  (-1,
                                   ((111,
                                     (-1,
                                      ((115,
                                        (-1,
                                         ((105,
                                           (-1,
                                            ((116,
                                              (-1,
                                               ((105,
                                                 (-1,
                                                  ((111,
                                                    (-1,
                                                     ((110,
                                                       (0,
                                                        ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
            (111,
             (-1,
              ((110,
                (-1, ((116, (-1, ((101, (-1, ((120, (-1, ((116, (1, ())),))),))),))),))),)))))),
         (111,
          (-1,
           ((112,
             (-1,
              ((101, (-1, ((110, (-1, ((105, (-1, ((110, (-1, ((103, (2, ())),))),))),))),))),))),
            (119, (-1, ((110, (-1, ((101, (-1, ((114, (3, ())),))),))),)))))))),
       -1)),
     False),
    ('S', 'root.context'),
    ('S', 'ASSERTED_UNVERIFIED')),
   (-1,
    ((97,
      (-1,
       ((115,
         (-1,
          ((115,
            (-1,
             ((105,
               (-1,
                ((103,
                  (-1,
                   ((110,
                     (-1,
                      ((109,
                        (-1,
                         ((101,
                           (-1,
                            ((110,
                              (-1,
                               ((116,
                                 (-1,
                                  ((95,
                                    (-1,
                                     ((112,
                                       (-1,
                                        ((97,
                                          (-1,
                                           ((114,
                                             (-1,
                                              ((101,
                                                (-1,
                                                 ((110,
                                                   (-1,
                                                    ((116,
                                                      (-1,
                                                       ((115,
                                                         (0,
                                                          ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
     (111,
      (-1,
       ((99,
         (-1,
          ((99,
            (-1,
             ((117,
               (-1,
                ((114,
                  (-1,
                   ((114,
                     (-1,
                      ((101,
                        (-1,
                         ((110,
                           (-1,
                            ((99,
                              (-1,
                               ((101,
                                 (-1,
                                  ((95,
                                    (-1,
                                     ((112,
                                       (-1,
                                        ((97,
                                          (-1,
                                           ((114,
                                             (-1,
                                              ((101,
                                                (-1,
                                                 ((110,
                                                   (-1,
                                                    ((116,
                                                      (1,
                                                       ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
     (112,
      (-1,
       ((97,
         (-1,
          ((114, (-1, ((101, (-1, ((110, (-1, ((116, (-1, ((115, (2, ())),))),))),))),))),))),))),
     (114, (-1, ((111, (-1, ((111, (-1, ((116, (3, ())),))),))),))),
     (115, (-1, ((116, (-1, ((97, (-1, ((116, (-1, ((101, (4, ())),))),))),))),))))),
   -1),
  ('S', 'ONE_RETAINED_ROW.1'),
  ('O',
   ('claimed_position', 'conditions', 'index', 'occurrence_id', 'project'),
   (('S', '0/7'),
    ('A',
     (('O',
       ('binding', 'owner', 'placement'),
       (('S', 'occurrence.Condition'), ('S', 'occurrence'), ('S', 'SELF')),
       (-1,
        ((98,
          (-1,
           ((105,
             (-1,
              ((110,
                (-1, ((100, (-1, ((105, (-1, ((110, (-1, ((103, (0, ())),))),))),))),))),))),))),
         (111, (-1, ((119, (-1, ((110, (-1, ((101, (-1, ((114, (1, ())),))),))),))),))),
         (112,
          (-1,
           ((108,
             (-1,
              ((97,
                (-1,
                 ((99,
                   (-1,
                    ((101,
                      (-1,
                       ((109,
                         (-1,
                          ((101, (-1, ((110, (-1, ((116, (2, ())),))),))),))),))),))),))),))),))))),
       -1),),
     True),
    ('I', 0),
    ('S', '03086c3b98d01d27dddac1908ff6cdafa27fd5988d82054481c58fa2e9776250'),
    ('S', 'occurrence.Project')),
   (-1,
    ((99,
      (-1,
       ((108,
         (-1,
          ((97,
            (-1,
             ((105,
               (-1,
                ((109,
                  (-1,
                   ((101,
                     (-1,
                      ((100,
                        (-1,
                         ((95,
                           (-1,
                            ((112,
                              (-1,
                               ((111,
                                 (-1,
                                  ((115,
                                    (-1,
                                     ((105,
                                       (-1,
                                        ((116,
                                          (-1,
                                           ((105,
                                             (-1,
                                              ((111,
                                                (-1,
                                                 ((110,
                                                   (0,
                                                    ())),))),))),))),))),))),))),))),))),))),))),))),))),))),))),
        (111,
         (-1,
          ((110,
            (-1,
             ((100,
               (-1,
                ((105,
                  (-1,
                   ((116,
                     (-1,
                      ((105,
                        (-1,
                         ((111, (-1, ((110, (-1, ((115, (1, ())),))),))),))),))),))),))),))),)))))),
     (105, (-1, ((110, (-1, ((100, (-1, ((101, (-1, ((120, (2, ())),))),))),))),))),
     (111,
      (-1,
       ((99,
         (-1,
          ((99,
            (-1,
             ((117,
               (-1,
                ((114,
                  (-1,
                   ((114,
                     (-1,
                      ((101,
                        (-1,
                         ((110,
                           (-1,
                            ((99,
                              (-1,
                               ((101,
                                 (-1,
                                  ((95,
                                    (-1,
                                     ((105,
                                       (-1,
                                        ((100,
                                          (3, ())),))),))),))),))),))),))),))),))),))),))),))),))),
     (112,
      (-1,
       ((114,
         (-1,
          ((111, (-1, ((106, (-1, ((101, (-1, ((99, (-1, ((116, (4, ())),))),))),))),))),))),))))),
   -1),
  ('S', 'SELECTED105_ONLY'),
  ('O',
   ('buffer', 'bytes', 'sha256'),
   (('S', 'source'),
    ('I', 3969),
    ('S', 'e7b0bdb12309142f15fbb751b29f606977a5631097862b0d3635195d8066696a')),
   (-1,
    ((98,
      (-1,
       ((117, (-1, ((102, (-1, ((102, (-1, ((101, (-1, ((114, (0, ())),))),))),))),))),
        (121, (-1, ((116, (-1, ((101, (-1, ((115, (1, ())),))),))),)))))),
     (115, (-1, ((104, (-1, ((97, (-1, ((50, (-1, ((53, (-1, ((54, (2, ())),))),))),))),))),))))),
   -1)),
 (-1,
  ((97,
    (-1,
     ((115,
       (-1,
        ((115,
          (-1,
           ((105,
             (-1,
              ((103,
                (-1,
                 ((110,
                   (-1,
                    ((109,
                      (-1,
                       ((101,
                         (-1,
                          ((110,
                            (-1, ((116, (-1, ((115, (0, ())),))),))),))),))),))),))),))),))),))),
      (116,
       (-1,
        ((116,
          (-1,
           ((114,
             (-1,
              ((105,
                (-1,
                 ((98,
                   (-1,
                    ((117,
                      (-1,
                       ((116,
                         (-1,
                          ((105,
                            (-1, ((111, (-1, ((110, (1, ())),))),))),))),))),))),))),))),))),)))))),
   (98,
    (-1,
     ((105,
       (-1,
        ((110,
          (-1,
           ((100,
             (-1, ((105, (-1, ((110, (-1, ((103, (-1, ((115, (2, ())),))),))),))),))),))),))),))),
   (99,
    (-1,
     ((111,
       (-1,
        ((109,
          (-1,
           ((112,
             (-1,
              ((108,
                (-1,
                 ((101,
                   (-1,
                    ((116,
                      (-1,
                       ((101,
                         (-1,
                          ((110,
                            (-1,
                             ((101,
                               (-1, ((115, (-1, ((115, (3, ())),))),))),))),))),))),))),))),))),))),
         (110,
          (-1,
           ((116, (-1, ((114, (-1, ((97, (-1, ((99, (-1, ((116, (4, ())),))),))),))),))),)))))),))),
   (103, (-1, ((114, (-1, ((111, (-1, ((117, (-1, ((112, (-1, ((115, (5, ())),))),))),))),))),))),
   (112,
    (-1,
     ((97,
       (-1,
        ((114,
          (-1,
           ((101,
             (-1,
              ((110,
                (-1,
                 ((116,
                   (-1,
                    ((95,
                      (-1,
                       ((99,
                         (-1,
                          ((111,
                            (-1,
                             ((110,
                               (-1,
                                ((116,
                                  (-1,
                                   ((101,
                                     (-1,
                                      ((120,
                                        (-1,
                                         ((116,
                                           (6, ())),))),))),))),))),))),))),))),))),))),))),))),))),
      (114,
       (-1, ((111, (-1, ((102, (-1, ((105, (-1, ((108, (-1, ((101, (7, ())),))),))),))),))),)))))),
   (114, (-1, ((111, (-1, ((119, (8, ())),))),))),
   (115,
    (-1,
     ((99, (-1, ((111, (-1, ((112, (-1, ((101, (9, ())),))),))),))),
      (111, (-1, ((117, (-1, ((114, (-1, ((99, (-1, ((101, (10, ())),))),))),))),)))))))),
 6)
_WHOLE_KEY = ('source', 0, 3969, 'sha256')
_BIND_KEYS = (('source', 730, 3968, 'sha256'),
 ('source', 3694, 3840, 'sha256'),
 ('source', 3694, 3840, 'sha256'),
 ('source', 3752, 3837, 'sha256'),
 ('source', 3711, 3739, 'sha256'),
 ('source', 2461, 2575, 'sha256'),
 ('source', 2461, 2541, 'sha256'),
 ('source', 2501, 2539, 'sha256'),
 ('source', 2541, 2545, 'sha256'),
 ('source', 3304, 3553, 'sha256'),
 ('source', 3304, 3427, 'sha256'),
 ('source', 3342, 3425, 'sha256'),
 ('source', 3427, 3525, 'sha256'),
 ('source', 2441, 2594, 'sha256'),
 ('source', 2441, 2456, 'sha256'),
 ('source', 2827, 3572, 'sha256'),
 ('source', 2827, 2938, 'sha256'),
 ('source', 2853, 2936, 'sha256'))
_RESULT_TABLE = (('E_API',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_API","contrac'
  b't":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","pr'
  b'oof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_ASSIGNMENT',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_ASSIGNMENT","'
  b'contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUAT'
  b'ED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner'
  b'":null}'),
 ('E_ATTRIBUTION',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_ATTRIBUTION",'
  b'"contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUA'
  b'TED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winne'
  b'r":null}'),
 ('E_BUFFER_COUNT',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_BUFFER_COUNT"'
  b',"contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALU'
  b'ATED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winn'
  b'er":null}'),
 ('E_BUFFER_ID',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_BUFFER_ID","c'
  b'ontract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATE'
  b'D","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner"'
  b':null}'),
 ('E_BUFFER_SIZE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_BUFFER_SIZE",'
  b'"contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUA'
  b'TED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winne'
  b'r":null}'),
 ('E_CANCELLED',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_CANCELLED","c'
  b'ontract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATE'
  b'D","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner"'
  b':null}'),
 ('E_COVERAGE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_COVERAGE","co'
  b'ntract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED'
  b'","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":'
  b'null}'),
 ('E_DUPLICATE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_DUPLICATE","c'
  b'ontract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATE'
  b'D","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner"'
  b':null}'),
 ('E_ENCODING',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_ENCODING","co'
  b'ntract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED'
  b'","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":'
  b'null}'),
 ('E_ESCAPE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_ESCAPE","cont'
  b'ract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED",'
  b'"proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":nu'
  b'll}'),
 ('E_FIELD',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_FIELD","contr'
  b'act":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","'
  b'proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":nul'
  b'l}'),
 ('E_GEOMETRY',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_GEOMETRY","co'
  b'ntract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED'
  b'","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":'
  b'null}'),
 ('E_INTERNAL',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_INTERNAL","co'
  b'ntract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED'
  b'","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":'
  b'null}'),
 ('E_JSON',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_JSON","contra'
  b'ct":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","p'
  b'roof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_MEMORY',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_MEMORY","cont'
  b'ract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED",'
  b'"proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":nu'
  b'll}'),
 ('E_MISSING',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_MISSING","con'
  b'tract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED"'
  b',"proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":n'
  b'ull}'),
 ('E_NUMBER_FORM',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_NUMBER_FORM",'
  b'"contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUA'
  b'TED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winne'
  b'r":null}'),
 ('E_OBSERVED',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_OBSERVED","co'
  b'ntract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED'
  b'","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":'
  b'null}'),
 ('E_PARENT',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_PARENT","cont'
  b'ract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED",'
  b'"proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":nu'
  b'll}'),
 ('E_PROFILE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_PROFILE","con'
  b'tract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED"'
  b',"proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":n'
  b'ull}'),
 ('E_RESOURCE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_RESOURCE","co'
  b'ntract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED'
  b'","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":'
  b'null}'),
 ('E_ROW',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_ROW","contrac'
  b't":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","pr'
  b'oof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_SHAPE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_SHAPE","contr'
  b'act":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","'
  b'proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":nul'
  b'l}'),
 ('E_SLOT',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_SLOT","contra'
  b'ct":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","p'
  b'roof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_SOURCE_DIGEST',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_SOURCE_DIGEST'
  b'","contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVAL'
  b'UATED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","win'
  b'ner":null}'),
 ('E_SPAN_DIGEST',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_SPAN_DIGEST",'
  b'"contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUA'
  b'TED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winne'
  b'r":null}'),
 ('E_TEXT',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_TEXT","contra'
  b'ct":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","p'
  b'roof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_TYPE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_TYPE","contra'
  b'ct":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","p'
  b'roof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_UINT',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_UINT","contra'
  b'ct":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","p'
  b'roof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'),
 ('E_WIRE_SIZE',
  b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_WIRE_SIZE","c'
  b'ontract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATE'
  b'D","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner"'
  b':null}'))
_SOURCE_SHA = 'e7b0bdb12309142f15fbb751b29f606977a5631097862b0d3635195d8066696a'
_DOMAIN = b'CM.SDK.OBSERVATION.1\x00'
_ABSENT = object()
_CONTROL_ESCAPES = (b'\\u0000', b'\\u0001', b'\\u0002', b'\\u0003', b'\\u0004', b'\\u0005', b'\\u0006', b'\\u0007', b'\\u0008', b'\\u0009', b'\\u000a', b'\\u000b', b'\\u000c', b'\\u000d', b'\\u000e', b'\\u000f', b'\\u0010', b'\\u0011', b'\\u0012', b'\\u0013', b'\\u0014', b'\\u0015', b'\\u0016', b'\\u0017', b'\\u0018', b'\\u0019', b'\\u001a', b'\\u001b', b'\\u001c', b'\\u001d', b'\\u001e', b'\\u001f')


import hashlib as _hashlib


_MEMORY_RESULT = b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_MEMORY","contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'
_CANCELLED_RESULT = b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_CANCELLED","contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'
_INTERNAL_RESULT = b'{"actual_value":null,"admission":"REFUSED","authority":"NOT_GRANTED","code":"E_INTERNAL","contract":"CM.SDK.OBSERVATION.RESULT.1","eligible_for_FINAL":false,"evaluation":"NOT_EVALUATED","proof":"UNVERIFIED","readiness":"REFUSED","runtime_pin":null,"status":"REFUSED","winner":null}'

_OTHER = 'other_text_constant_comparisons'


def _result(code):
    if type(code) is str and len(code) <= 32:
        for name, value in _RESULT_TABLE:
            if code == name:
                return value
    for name, value in _RESULT_TABLE:
        if name == 'E_INTERNAL':
            return value
    raise RuntimeError('fixed result table unavailable')


def _spec_field(spec, name):
    return spec[2][spec[1].index(name)]


def _take_field(obj, name, state):
    # The lookup compares trusted constant names only. Input keys were already
    # dispatched and items put into the corresponding structural order.
    state.debit(_BOOK)
    index = obj.spec[1].index(name)
    optional = obj.spec[4]
    if obj.missing_optional:
        if index == optional:
            return _ABSENT
        if index > optional:
            index -= 1
    return obj.items[index][1]


def _key_compare(left, right, state, category):
    for index in range(min(len(left), len(right))):
        state.debit(category)
        if left[index] != right[index]:
            state.debit(category)
            return -1 if left[index] < right[index] else 1
    state.debit(category)
    return -1 if len(left) < len(right) else 1 if len(left) > len(right) else 0


def _order_items(obj, state, category):
    # No hidden input-key hashing or interpreter sorting comparisons.
    for target in range(len(obj.items)):
        best = target
        for index in range(len(obj.items)):
            state.debit(category)
            if index <= target:
                continue
            if _key_compare(obj.items[index][0], obj.items[best][0], state, category) < 0:
                best = index
        if best != target:
            obj.items[target], obj.items[best] = obj.items[best], obj.items[target]


def _dispatch_key(key, trie, state):
    # The immutable sparse trie has <=16 alternatives at any step. Binary
    # dispatch needs at most five billed comparisons per decoded key character.
    state.debit(_OTHER)
    node = trie
    for char in key:
        code = ord(char)
        children = node[1]
        low, high = 0, len(children)
        found = None
        while low < high:
            middle = (low + high) // 2
            expected, child = children[middle]
            state.debit(_OTHER)
            if code == expected:
                found = child
                break
            if code < expected:
                high = middle
            else:
                low = middle + 1
        if found is None:
            return -1
        node = found
    return node[0]


def _shape(value, spec, state, nullable=False):
    state.debit(_BOOK)
    if nullable and value is None:
        return
    kind = spec[0]
    if kind == 'O':
        if type(value) is not _Object:
            raise _Reject('E_TYPE')
        _order_items(value, state, 'shape_key_selection')
        present = 0
        for key, unused in value.items:
            index = _dispatch_key(key, spec[3], state)
            if index < 0:
                raise _Reject('E_FIELD')
            present |= 1 << index
        for index in range(len(spec[1])):
            state.debit(_BOOK)
            if index != spec[4] and not (present & (1 << index)):
                raise _Reject('E_MISSING')
        value.spec = spec
        value.missing_optional = spec[4] >= 0 and not (present & (1 << spec[4]))
        for position, pair in enumerate(value.items):
            index = position + (1 if value.missing_optional and position >= spec[4] else 0)
            _shape(pair[1], spec[2][index], state, nullable=index == spec[4])
    elif kind == 'A':
        if type(value) is not list:
            raise _Reject('E_TYPE')
        if not spec[2] and len(value) != len(spec[1]):
            raise _Reject('E_SHAPE')
        for index, item in enumerate(value):
            child = spec[1][0] if spec[2] else spec[1][index]
            _shape(item, child, state)
    elif kind == 'S':
        if type(value) is not str:
            raise _Reject('E_TYPE')
    elif kind == 'I':
        if type(value) is not int:
            raise _Reject('E_TYPE')
    elif kind == 'N':
        if value is not None:
            raise _Reject('E_TYPE')
    else:
        raise _Reject('E_INTERNAL')


def _same_text(left, right, state):
    state.debit(_OTHER)
    if len(left) != len(right):
        return False
    for index in range(len(left)):
        state.debit(_OTHER)
        if left[index] != right[index]:
            return False
    return True


def _constant(value, spec, state, failure):
    kind = spec[0]
    if kind == 'O':
        for index, name in enumerate(spec[1]):
            _constant(_take_field(value, name, state), spec[2][index], state, failure)
    elif kind == 'A':
        if len(value) != len(spec[1]):
            raise _Reject(failure)
        for item, child in zip(value, spec[1]):
            _constant(item, child, state, failure)
    elif kind == 'S':
        if not _same_text(value, spec[1], state):
            raise _Reject(failure)
    else:
        state.debit(_BOOK)
        if value != spec[1]:
            raise _Reject(failure)


def _fields(obj, spec, names, state, failure):
    for name in names:
        _constant(_take_field(obj, name, state), _spec_field(spec, name), state, failure)


def _identity(root, state):
    _fields(root, _PROFILE_SPEC, ('contract', 'profile', 'scope', 'completeness'), state, 'E_PROFILE')
    source = _take_field(root, 'source', state)
    _fields(source, _spec_field(_PROFILE_SPEC, 'source'), ('buffer', 'bytes'), state, 'E_PROFILE')
    _constant(_take_field(root, 'attribution', state), _spec_field(_PROFILE_SPEC, 'attribution'), state, 'E_ATTRIBUTION')
    row = _take_field(root, 'row', state)
    _fields(row, _spec_field(_PROFILE_SPEC, 'row'), ('claimed_position', 'index', 'occurrence_id', 'project'), state, 'E_ROW')
    assignments = _take_field(root, 'assignments', state)
    assignment_specs = _spec_field(_PROFILE_SPEC, 'assignments')[1]
    for value, spec in zip(assignments, assignment_specs):
        _fields(value, spec, ('id', 'name', 'source_order', 'claimed_position', 'element', 'value'), state, 'E_ASSIGNMENT')
    groups = _take_field(root, 'groups', state)
    group_specs = _spec_field(_PROFILE_SPEC, 'groups')[1]
    for value, spec in zip(groups, group_specs):
        _fields(value, spec, ('name', 'assignment_id', 'completeness'), state, 'E_ASSIGNMENT')


def _coverage(root, state):
    row = _take_field(root, 'row', state)
    arrays = [(_take_field(row, 'conditions', state), _spec_field(_spec_field(_PROFILE_SPEC, 'row'), 'conditions'))]
    assignments = _take_field(root, 'assignments', state)
    specs = _spec_field(_PROFILE_SPEC, 'assignments')[1]
    for index in range(2):
        arrays.append((_take_field(assignments[index], 'conditions', state), _spec_field(specs[index], 'conditions')))
    # This bounded three-entry scheduling scratch is part of fixed bookkeeping;
    # no typed view or copied input tree is constructed.
    for actual, expected in arrays:
        if len(actual) != len(expected[1]):
            raise _Reject('E_COVERAGE')
        for value, spec in zip(actual, expected[1]):
            _fields(value, spec, ('owner', 'placement', 'binding'), state, 'E_COVERAGE')


def _hex_digest(value, state, failure):
    state.debit(_OTHER)
    if len(value) != 64:
        raise _Reject(failure)
    for char in value:
        state.debit(_OTHER, 2)
        number = ord(char)
        if not (48 <= number <= 57 or 97 <= number <= 102):
            raise _Reject(failure)


class _HashMemo:
    def __init__(self, state, source):
        self.state = state
        self.source = memoryview(source)
        self.cache = {}

    def digest(self, key):
        state = self.state
        state.debit('memo')
        cached = self.cache.get(key, _ABSENT)
        if cached is not _ABSENT:
            return cached
        buffer_id, start, end, algorithm = key
        if (buffer_id != 'source' or algorithm != 'sha256' or type(start) is not int
                or type(end) is not int or not 0 <= start < end <= len(self.source)):
            raise _Reject('E_RESOURCE')
        size = end - start
        if size > state.raw_hash_cap - state.raw_hash_used or state.memo_entries >= 18:
            raise _Reject('E_RESOURCE')
        state.reserve('memo_entries', 128)
        state.raw_hash_used += size
        state.memo_entries += 1
        context = _hashlib.sha256()
        for offset in range(start, end, 1024):
            chunk = self.source[offset:min(offset + 1024, end)]
            state.debit('raw_and_canonical_hashing', len(chunk))
            state.hash_chunks += 1
            state.max_hash_chunk = max(state.max_hash_chunk, len(chunk))
            context.update(chunk)
        computed = context.hexdigest()
        state.debit('memo')
        self.cache[key] = computed
        return computed


def _assert_range_digest(asserted, memo, key, state, fixed=None):
    _hex_digest(asserted, state, 'E_SPAN_DIGEST')
    computed = memo.digest(key)
    if not _same_text(asserted, computed, state):
        raise _Reject('E_SPAN_DIGEST')
    if fixed is not None and not _same_text(asserted, fixed, state):
        raise _Reject('E_SPAN_DIGEST')


def _bindings(root, source, memo, state):
    records = _take_field(root, 'bindings', state)
    specs = _spec_field(_PROFILE_SPEC, 'bindings')[1]
    for index, (record, spec) in enumerate(zip(records, specs)):
        _fields(record, spec, ('id', 'buffer'), state, 'E_SLOT')
        start = _take_field(record, 'start', state)
        end = _take_field(record, 'end', state)
        expected_start, expected_end = _BIND_KEYS[index][1:3]
        state.debit(_BOOK, 3)
        if not 0 <= start < end <= 3969 or start != expected_start or end != expected_end:
            raise _Reject('E_GEOMETRY')
        text = _take_field(record, 'text', state)
        state.debit(_OTHER)
        if not text or len(text) != end - start:
            raise _Reject('E_TEXT')
        for offset, char in enumerate(text):
            state.debit(_OTHER)
            if ord(char) != source[start + offset]:
                raise _Reject('E_TEXT')
        if not _same_text(text, _spec_field(spec, 'text')[1], state):
            raise _Reject('E_TEXT')
        _assert_range_digest(_take_field(record, 'sha256', state), memo, _BIND_KEYS[index], state, _spec_field(spec, 'sha256')[1])


class _Canonical:
    def __init__(self, state):
        state.reserve('canonical_sink', 16384)
        self.state = state
        self.buffer = bytearray(16384)
        self.used = 0

    def emit(self, value):
        if len(value) > 16384 - self.used:
            raise _Reject('E_RESOURCE')
        self.state.debit('canonical_emission', len(value))
        for byte in value:
            self.buffer[self.used] = byte
            self.used += 1

    def char(self, number):
        if self.used >= 16384:
            raise _Reject('E_RESOURCE')
        self.state.debit('canonical_emission')
        self.buffer[self.used] = number
        self.used += 1

    def string(self, value):
        self.char(34)
        for char in value:
            code = ord(char)
            if code < 32:
                self.emit(_CONTROL_ESCAPES[code])
            elif code == 34:
                self.emit(b'\\"')
            elif code == 92:
                self.emit(b'\\\\')
            else:
                self.char(code)
        self.char(34)

    def value(self, value):
        if type(value) is _Object:
            _order_items(value, self.state, 'canonical_key_selection')
            self.char(123)
            for index, (name, item) in enumerate(value.items):
                if index:
                    self.char(44)
                self.string(name)
                self.char(58)
                self.value(item)
            self.char(125)
        elif type(value) is list:
            self.char(91)
            for index, item in enumerate(value):
                if index:
                    self.char(44)
                self.value(item)
            self.char(93)
        elif type(value) is str:
            self.string(value)
        elif type(value) is int:
            # UInt32 formatting is bounded to ten digits. These temporary
            # scalar buffers belong to fixed call bookkeeping, never source.
            self.emit(str(value).encode('ascii'))
        elif value is None:
            self.emit(b'null')
        else:
            raise _Reject('E_INTERNAL')

    def digest(self):
        size = len(_DOMAIN) + self.used
        if size > self.state.canonical_hash_cap - self.state.canonical_hash_used:
            raise _Reject('E_RESOURCE')
        self.state.canonical_hash_used += size
        context = _hashlib.sha256()
        for segment in (memoryview(_DOMAIN), memoryview(self.buffer)[:self.used]):
            for start in range(0, len(segment), 1024):
                chunk = segment[start:start + 1024]
                self.state.debit('raw_and_canonical_hashing', len(chunk))
                self.state.hash_chunks += 1
                self.state.max_hash_chunk = max(self.state.max_hash_chunk, len(chunk))
                context.update(chunk)
        return context.hexdigest()


def observe_v1(wire: bytes, buffers: tuple, cancel: bool = False) -> bytes:
    """Check only the fixed unverified observation; every returned result refuses admission."""
    try:
        if type(wire) is not bytes or type(buffers) is not tuple or type(cancel) is not bool:
            return _result('E_API')
        if cancel:
            return _result('E_CANCELLED')
        if len(buffers) != 1:
            return _result('E_BUFFER_COUNT')
        pair = buffers[0]
        if type(pair) is not tuple or len(pair) != 2 or type(pair[0]) is not str or type(pair[1]) is not bytes:
            return _result('E_API')
        if len(pair[0]) != 6 or pair[0] != 'source':
            return _result('E_BUFFER_ID')
        source = pair[1]
        if len(source) != 3969:
            return _result('E_BUFFER_SIZE')
        if len(wire) > 65536:
            return _result('E_WIRE_SIZE')
        state = _State()
        state.checkpoint()
        root = _Scanner(state, wire).parse()
        state.checkpoint()
        _shape(root, _PROFILE_SPEC, state)
        state.checkpoint()
        _identity(root, state)
        state.checkpoint()
        _coverage(root, state)
        state.checkpoint()
        memo = _HashMemo(state, source)
        asserted = _take_field(_take_field(root, 'source', state), 'sha256', state)
        _hex_digest(asserted, state, 'E_SOURCE_DIGEST')
        if not _same_text(asserted, _SOURCE_SHA, state):
            raise _Reject('E_SOURCE_DIGEST')
        computed = memo.digest(_WHOLE_KEY)
        if not _same_text(computed, _SOURCE_SHA, state) or not _same_text(computed, asserted, state):
            raise _Reject('E_SOURCE_DIGEST')
        state.checkpoint()
        _bindings(root, source, memo, state)
        state.checkpoint()
        parent = _take_field(root, 'parent_context', state)
        if parent is not _ABSENT and parent is not None:
            _constant(parent, _spec_field(_PROFILE_SPEC, 'parent_context'), state, 'E_PARENT')
        state.checkpoint()
        canonical = _Canonical(state)
        canonical.value(root)
        canonical.digest()
        state.checkpoint()
        return _result('E_OBSERVED')
    except _Reject as error:
        try:
            return _result(error.code)
        except MemoryError:
            return _MEMORY_RESULT
        except KeyboardInterrupt:
            return _CANCELLED_RESULT
        except Exception:
            return _INTERNAL_RESULT
    except MemoryError:
        return _MEMORY_RESULT
    except KeyboardInterrupt:
        return _CANCELLED_RESULT
    except Exception:
        return _INTERNAL_RESULT
