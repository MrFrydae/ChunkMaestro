"""Inert v2 validation of caller-owned bytes. Never grants execution authority."""
from typing import NamedTuple
import hashlib
import re
import time

POLICY_SHA256 = "0d2f27181b7f2166d2b5192f86331d4769a03993970320c600637e404dc2621a"
_DOMAIN = b"ChunkMaestro/H1/private-input/v2\x00"

class Result(NamedTuple):
    result: str
    code: str = "OK"
    field: str = "inputs"
    receipt_authentication: str = "UNVERIFIED"
    source_binding: str = "UNVERIFIED"
    build_closure: str = "UNVERIFIED"
    confinement: str = "UNVERIFIED"
    executable_compatibility: str = "UNVERIFIED"
    execution_authorized: bool = False
    installed_authority: bool = False
    admission: str = "REFUSED"
    readiness: str = "REFUSED"
    runtime_pin: None = None

_ERROR_CODES = frozenset(('API_CAP', 'API_PAIR', 'API_TOTAL', 'API_TYPE', 'ARRAY_CAP', 'ARRAY_MIN', 'BLOB_DIGEST', 'BLOB_ID', 'BLOB_SIZE', 'CHILD_BINDING', 'CHILD_NAME', 'CONST', 'DEADLINE', 'DIRECTORY_BYTES', 'DIRECTORY_EDGES', 'DIRECTORY_ROLE', 'DUPLICATE_BLOB', 'DUPLICATE_ID', 'DUPLICATE_KEY', 'DUPLICATE_ROOT', 'ENUM', 'ENV_DUPLICATE', 'ENV_NAMESPACE', 'ENV_VALUE', 'FOREST_CYCLE', 'FOREST_REACHABILITY', 'GRAPH_DEPTH_CYCLE', 'GRAPH_EDGES', 'GRAPH_REF', 'INPUT_SET_ID', 'INTEGER', 'INVOCATION', 'JSON_DEPTH', 'JSON_NODES', 'JSON_PROPERTIES', 'JSON_STRING', 'JSON_SYNTAX', 'JSON_TRAILING', 'MISSING_FIELD', 'NAMESPACE_ROLE', 'ORIGIN_KIND', 'PATH_LABEL', 'PAYLOAD_BINDING', 'POLICY_NAMESPACE', 'POLICY_SUBJECT', 'RECEIPT_IDENTITY', 'RECEIPT_INTEGRITY', 'RECEIPT_SUBJECT', 'RECEIPT_TOTAL', 'REQUIRED_DISTINCT', 'REQUIRED_KIND', 'ROLE_ARCHITECTURE', 'ROOT_OVERLAP', 'ROOT_PARENT', 'SCHEMA_TYPE', 'STORE_COVERAGE', 'STRING_LENGTH', 'STRING_PATTERN', 'SUBJECT_BINDING', 'SUPERVISOR_NAMESPACE', 'SUPERVISOR_ROLE', 'TRUST_VERIFIER_UNIMPLEMENTED', 'UNKNOWN_FIELD', 'UNREFERENCED_BLOB'))


class _Refusal(Exception):
    pass

def _need(ok, code):
    if not ok:
        raise _Refusal(code)

_POLICY = {'admission': 'REFUSED',
 'caps': {'argument_bytes': 1024,
          'argv': 64,
          'blob_bytes': 16777216,
          'cooperative_deadline_milliseconds': 2000,
          'decoded_string_bytes': 4096,
          'directory_children': 128,
          'directory_document_bytes': 16384,
          'directory_documents_total_bytes': 524288,
          'directory_edges': 127,
          'env_key_bytes': 32,
          'env_value_bytes': 1024,
          'environment_entries': 5,
          'environments': 8,
          'hash_chunk_bytes': 65536,
          'id_bytes': 64,
          'inputs': 128,
          'integer_digits': 10,
          'integer_maximum': 2147483647,
          'json_depth': 16,
          'json_nodes_all_documents': 32768,
          'json_nodes_per_document': 8192,
          'manifest_bytes': 262144,
          'namespaces': 8,
          'path_bytes': 1024,
          'path_component_bytes': 255,
          'prerequisite_edges': 256,
          'properties_per_object': 64,
          'provided_blobs': 256,
          'provided_total_bytes': 33554432,
          'raw_string_token_bytes': 24578,
          'receipt_document_bytes': 32768,
          'receipt_documents_total_bytes': 1048576,
          'receipt_edges': 256,
          'receipt_payload_bytes': 65536,
          'receipts': 64,
          'supervisors': 8},
 'environment_keys': ['HOME', 'TMPDIR', 'LANG', 'LC_ALL', 'TZ'],
 'execution_operations': False,
 'filesystem_operations': False,
 'id': 'cm-h1-memory-preflight-v2',
 'receipt_kinds': ['archive-source',
                   'toolchain-imports',
                   'os-kernel',
                   'independent-f1',
                   'independent-security-design',
                   'independent-dependency-design',
                   'environment-source',
                   'namespace-policy',
                   'supervisor-policy',
                   'artifact-origin',
                   'condition'],
 'required_receipt_kinds': ['archive-source',
                            'toolchain-imports',
                            'os-kernel',
                            'independent-f1',
                            'independent-security-design',
                            'independent-dependency-design',
                            'environment-source',
                            'namespace-policy',
                            'supervisor-policy'],
 'string_repertoire': 'ASCII printable U+0020..U+007E only after decoding',
 'trust_verifier_registry': []}
_SCHEMA = {'$defs': {'blob-spec': {'additionalProperties': False,
                         'properties': {'bytes': {'maximum': 16777216,
                                                  'minimum': 0,
                                                  'type': 'integer'},
                                        'id': {'maxLength': 64,
                                               'minLength': 1,
                                               'pattern': '^b:[a-z0-9][a-z0-9._-]{0,61}$',
                                               'type': 'string'},
                                        'sha256': {'maxLength': 64,
                                                   'minLength': 1,
                                                   'pattern': '^[0-9a-f]{64}$',
                                                   'type': 'string'}},
                         'required': ['id', 'bytes', 'sha256'],
                         'type': 'object'},
           'directory-document': {'additionalProperties': False,
                                  'properties': {'children': {'items': {'additionalProperties': False,
                                                                        'properties': {'input_id': {'maxLength': 64,
                                                                                                    'minLength': 1,
                                                                                                    'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                                                    'type': 'string'},
                                                                                       'name': {'maxLength': 255,
                                                                                                'minLength': 1,
                                                                                                'type': 'string'}},
                                                                        'required': ['name',
                                                                                     'input_id'],
                                                                        'type': 'object'},
                                                              'maxItems': 128,
                                                              'minItems': 0,
                                                              'type': 'array'},
                                                 'schema': {'const': 2}},
                                  'required': ['schema', 'children'],
                                  'type': 'object'},
           'environment': {'additionalProperties': False,
                           'properties': {'entries': {'items': {'additionalProperties': False,
                                                                'properties': {'justification_receipt_id': {'maxLength': 64,
                                                                                                            'minLength': 1,
                                                                                                            'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                                                            'type': 'string'},
                                                                               'key': {'enum': ['HOME',
                                                                                                'TMPDIR',
                                                                                                'LANG',
                                                                                                'LC_ALL',
                                                                                                'TZ']},
                                                                               'value': {'maxLength': 1024,
                                                                                         'minLength': 1,
                                                                                         'type': 'string'}},
                                                                'required': ['key',
                                                                             'value',
                                                                             'justification_receipt_id'],
                                                                'type': 'object'},
                                                      'maxItems': 5,
                                                      'minItems': 0,
                                                      'type': 'array'},
                                          'id': {'maxLength': 64,
                                                 'minLength': 1,
                                                 'pattern': '^e:[a-z0-9][a-z0-9._-]{0,61}$',
                                                 'type': 'string'}},
                           'required': ['id', 'entries'],
                           'type': 'object'},
           'input': {'additionalProperties': False,
                     'properties': {'architecture': {'enum': ['x86_64', 'aarch64', 'data']},
                                    'blob_id': {'maxLength': 64,
                                                'minLength': 1,
                                                'pattern': '^b:[a-z0-9][a-z0-9._-]{0,61}$',
                                                'type': 'string'},
                                    'claimed_path': {'maxLength': 1024,
                                                     'minLength': 1,
                                                     'pattern': '^/[^\\u0000]*$',
                                                     'type': 'string'},
                                    'id': {'maxLength': 64,
                                           'minLength': 1,
                                           'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                           'type': 'string'},
                                    'kind': {'enum': ['regular-file', 'directory-manifest']},
                                    'origin_receipt_id': {'maxLength': 64,
                                                          'minLength': 1,
                                                          'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                          'type': 'string'},
                                    'role': {'enum': ['namespace-root',
                                                      'directory',
                                                      'cwd',
                                                      'home',
                                                      'temp',
                                                      'cache',
                                                      'runtime-root',
                                                      'h1-executable',
                                                      'supervisor-executable',
                                                      'native-library',
                                                      'managed-assembly',
                                                      'configuration',
                                                      'data']}},
                     'required': ['id',
                                  'blob_id',
                                  'claimed_path',
                                  'kind',
                                  'role',
                                  'architecture',
                                  'origin_receipt_id'],
                     'type': 'object'},
           'namespace': {'additionalProperties': False,
                         'properties': {'cache_input_id': {'maxLength': 64,
                                                           'minLength': 1,
                                                           'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                           'type': 'string'},
                                        'cwd_input_id': {'maxLength': 64,
                                                         'minLength': 1,
                                                         'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                         'type': 'string'},
                                        'home_input_id': {'maxLength': 64,
                                                          'minLength': 1,
                                                          'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                          'type': 'string'},
                                        'id': {'maxLength': 64,
                                               'minLength': 1,
                                               'pattern': '^n:[a-z0-9][a-z0-9._-]{0,61}$',
                                               'type': 'string'},
                                        'policy_receipt_id': {'maxLength': 64,
                                                              'minLength': 1,
                                                              'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                              'type': 'string'},
                                        'root_input_id': {'maxLength': 64,
                                                          'minLength': 1,
                                                          'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                          'type': 'string'},
                                        'runtime_root_input_id': {'maxLength': 64,
                                                                  'minLength': 1,
                                                                  'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                  'type': 'string'},
                                        'temp_input_id': {'maxLength': 64,
                                                          'minLength': 1,
                                                          'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                          'type': 'string'}},
                         'required': ['id',
                                      'root_input_id',
                                      'cwd_input_id',
                                      'home_input_id',
                                      'temp_input_id',
                                      'cache_input_id',
                                      'runtime_root_input_id',
                                      'policy_receipt_id'],
                         'type': 'object'},
           'prerequisite': {'additionalProperties': False,
                            'properties': {'condition_receipt_id': {'maxLength': 64,
                                                                    'minLength': 1,
                                                                    'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                    'type': 'string'},
                                           'from_input_id': {'maxLength': 64,
                                                             'minLength': 1,
                                                             'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                             'type': 'string'},
                                           'to_input_id': {'maxLength': 64,
                                                           'minLength': 1,
                                                           'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                           'type': 'string'}},
                            'required': ['from_input_id', 'to_input_id', 'condition_receipt_id'],
                            'type': 'object'},
           'receipt-document': {'additionalProperties': False,
                                'properties': {'architecture': {'enum': ['x86_64', 'aarch64']},
                                               'id': {'maxLength': 64,
                                                      'minLength': 1,
                                                      'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                      'type': 'string'},
                                               'kind': {'enum': ['archive-source',
                                                                 'toolchain-imports',
                                                                 'os-kernel',
                                                                 'independent-f1',
                                                                 'independent-security-design',
                                                                 'independent-dependency-design',
                                                                 'environment-source',
                                                                 'namespace-policy',
                                                                 'supervisor-policy',
                                                                 'artifact-origin',
                                                                 'condition']},
                                               'payload_blob_id': {'maxLength': 64,
                                                                   'minLength': 1,
                                                                   'pattern': '^b:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                   'type': 'string'},
                                               'payload_bytes': {'maximum': 65536,
                                                                 'minimum': 1,
                                                                 'type': 'integer'},
                                               'payload_sha256': {'maxLength': 64,
                                                                  'minLength': 1,
                                                                  'pattern': '^[0-9a-f]{64}$',
                                                                  'type': 'string'},
                                               'requested_verifier_id': {'type': 'null'},
                                               'requires': {'items': {'maxLength': 64,
                                                                      'minLength': 1,
                                                                      'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                      'type': 'string'},
                                                            'maxItems': 64,
                                                            'minItems': 0,
                                                            'type': 'array'},
                                               'schema': {'const': 2},
                                               'subjects': {'items': {'additionalProperties': False,
                                                                      'properties': {'architecture': {'enum': ['x86_64',
                                                                                                               'aarch64',
                                                                                                               'data']},
                                                                                     'bytes': {'maximum': 16777216,
                                                                                               'minimum': 0,
                                                                                               'type': 'integer'},
                                                                                     'input_id': {'maxLength': 64,
                                                                                                  'minLength': 1,
                                                                                                  'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                                                  'type': 'string'},
                                                                                     'sha256': {'maxLength': 64,
                                                                                                'minLength': 1,
                                                                                                'pattern': '^[0-9a-f]{64}$',
                                                                                                'type': 'string'}},
                                                                      'required': ['input_id',
                                                                                   'sha256',
                                                                                   'bytes',
                                                                                   'architecture'],
                                                                      'type': 'object'},
                                                            'maxItems': 128,
                                                            'minItems': 1,
                                                            'type': 'array'}},
                                'required': ['schema',
                                             'id',
                                             'kind',
                                             'architecture',
                                             'subjects',
                                             'requires',
                                             'payload_blob_id',
                                             'payload_sha256',
                                             'payload_bytes',
                                             'requested_verifier_id'],
                                'type': 'object'},
           'receipt-spec': {'additionalProperties': False,
                            'properties': {'blob_id': {'maxLength': 64,
                                                       'minLength': 1,
                                                       'pattern': '^b:[a-z0-9][a-z0-9._-]{0,61}$',
                                                       'type': 'string'},
                                           'bytes': {'maximum': 32768,
                                                     'minimum': 1,
                                                     'type': 'integer'},
                                           'id': {'maxLength': 64,
                                                  'minLength': 1,
                                                  'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                  'type': 'string'},
                                           'kind': {'enum': ['archive-source',
                                                             'toolchain-imports',
                                                             'os-kernel',
                                                             'independent-f1',
                                                             'independent-security-design',
                                                             'independent-dependency-design',
                                                             'environment-source',
                                                             'namespace-policy',
                                                             'supervisor-policy',
                                                             'artifact-origin',
                                                             'condition']},
                                           'sha256': {'maxLength': 64,
                                                      'minLength': 1,
                                                      'pattern': '^[0-9a-f]{64}$',
                                                      'type': 'string'}},
                            'required': ['id', 'kind', 'blob_id', 'sha256', 'bytes'],
                            'type': 'object'},
           'supervisor': {'additionalProperties': False,
                          'properties': {'environment_id': {'maxLength': 64,
                                                            'minLength': 1,
                                                            'pattern': '^e:[a-z0-9][a-z0-9._-]{0,61}$',
                                                            'type': 'string'},
                                         'executable_input_id': {'maxLength': 64,
                                                                 'minLength': 1,
                                                                 'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                 'type': 'string'},
                                         'id': {'maxLength': 64,
                                                'minLength': 1,
                                                'pattern': '^s:[a-z0-9][a-z0-9._-]{0,61}$',
                                                'type': 'string'},
                                         'namespace_id': {'maxLength': 64,
                                                          'minLength': 1,
                                                          'pattern': '^n:[a-z0-9][a-z0-9._-]{0,61}$',
                                                          'type': 'string'},
                                         'policy_receipt_id': {'maxLength': 64,
                                                               'minLength': 1,
                                                               'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                               'type': 'string'}},
                          'required': ['id',
                                       'executable_input_id',
                                       'environment_id',
                                       'namespace_id',
                                       'policy_receipt_id'],
                          'type': 'object'}},
 '$id': 'urn:chunkmaestro:h1-memory-preflight:design-v2',
 '$schema': 'https://json-schema.org/draft/2020-12/schema',
 'additionalProperties': False,
 'properties': {'architecture': {'enum': ['x86_64', 'aarch64']},
                'blob_specs': {'items': {'$ref': '#/$defs/blob-spec'},
                               'maxItems': 256,
                               'minItems': 1,
                               'type': 'array'},
                'eligibleFINAL': {'const': False},
                'environments': {'items': {'$ref': '#/$defs/environment'},
                                 'maxItems': 8,
                                 'minItems': 1,
                                 'type': 'array'},
                'input_set_id': {'maxLength': 64,
                                 'minLength': 1,
                                 'pattern': '^[0-9a-f]{64}$',
                                 'type': 'string'},
                'inputs': {'items': {'$ref': '#/$defs/input'},
                           'maxItems': 128,
                           'minItems': 1,
                           'type': 'array'},
                'invocation_data': {'additionalProperties': False,
                                    'properties': {'argv': {'items': {'maxLength': 1024,
                                                                      'minLength': 1,
                                                                      'type': 'string'},
                                                            'maxItems': 64,
                                                            'minItems': 1,
                                                            'type': 'array'},
                                                   'cwd_input_id': {'maxLength': 64,
                                                                    'minLength': 1,
                                                                    'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                    'type': 'string'},
                                                   'environment_id': {'maxLength': 64,
                                                                      'minLength': 1,
                                                                      'pattern': '^e:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                      'type': 'string'},
                                                   'executable_input_id': {'maxLength': 64,
                                                                           'minLength': 1,
                                                                           'pattern': '^i:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                           'type': 'string'},
                                                   'namespace_id': {'maxLength': 64,
                                                                    'minLength': 1,
                                                                    'pattern': '^n:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                    'type': 'string'},
                                                   'supervisor_id': {'maxLength': 64,
                                                                     'minLength': 1,
                                                                     'pattern': '^s:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                     'type': 'string'}},
                                    'required': ['executable_input_id',
                                                 'cwd_input_id',
                                                 'environment_id',
                                                 'supervisor_id',
                                                 'namespace_id',
                                                 'argv'],
                                    'type': 'object'},
                'namespaces': {'items': {'$ref': '#/$defs/namespace'},
                               'maxItems': 8,
                               'minItems': 1,
                               'type': 'array'},
                'policy_id': {'const': '0d2f27181b7f2166d2b5192f86331d4769a03993970320c600637e404dc2621a'},
                'prerequisites': {'items': {'$ref': '#/$defs/prerequisite'},
                                  'maxItems': 256,
                                  'minItems': 0,
                                  'type': 'array'},
                'receipts': {'items': {'$ref': '#/$defs/receipt-spec'},
                             'maxItems': 64,
                             'minItems': 9,
                             'type': 'array'},
                'required_receipts': {'additionalProperties': False,
                                      'properties': {'archive-source': {'maxLength': 64,
                                                                        'minLength': 1,
                                                                        'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                        'type': 'string'},
                                                     'environment-source': {'maxLength': 64,
                                                                            'minLength': 1,
                                                                            'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                            'type': 'string'},
                                                     'independent-dependency-design': {'maxLength': 64,
                                                                                       'minLength': 1,
                                                                                       'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                                       'type': 'string'},
                                                     'independent-f1': {'maxLength': 64,
                                                                        'minLength': 1,
                                                                        'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                        'type': 'string'},
                                                     'independent-security-design': {'maxLength': 64,
                                                                                     'minLength': 1,
                                                                                     'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                                     'type': 'string'},
                                                     'namespace-policy': {'maxLength': 64,
                                                                          'minLength': 1,
                                                                          'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                          'type': 'string'},
                                                     'os-kernel': {'maxLength': 64,
                                                                   'minLength': 1,
                                                                   'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                   'type': 'string'},
                                                     'supervisor-policy': {'maxLength': 64,
                                                                           'minLength': 1,
                                                                           'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                           'type': 'string'},
                                                     'toolchain-imports': {'maxLength': 64,
                                                                           'minLength': 1,
                                                                           'pattern': '^r:[a-z0-9][a-z0-9._-]{0,61}$',
                                                                           'type': 'string'}},
                                      'required': ['archive-source',
                                                   'toolchain-imports',
                                                   'os-kernel',
                                                   'independent-f1',
                                                   'independent-security-design',
                                                   'independent-dependency-design',
                                                   'environment-source',
                                                   'namespace-policy',
                                                   'supervisor-policy'],
                                      'type': 'object'},
                'runtime_pin': {'type': 'null'},
                'schema': {'const': 2},
                'source_head_claim': {'maxLength': 40,
                                      'minLength': 1,
                                      'pattern': '^[0-9a-f]{40}$',
                                      'type': 'string'},
                'source_tree_claim': {'maxLength': 40,
                                      'minLength': 1,
                                      'pattern': '^[0-9a-f]{40}$',
                                      'type': 'string'},
                'stage': {'const': 'MEMORY_ONLY_STATIC_PREFLIGHT'},
                'supervisors': {'items': {'$ref': '#/$defs/supervisor'},
                                'maxItems': 8,
                                'minItems': 1,
                                'type': 'array'}},
 'required': ['schema',
              'stage',
              'runtime_pin',
              'eligibleFINAL',
              'policy_id',
              'source_head_claim',
              'source_tree_claim',
              'architecture',
              'input_set_id',
              'blob_specs',
              'inputs',
              'receipts',
              'required_receipts',
              'prerequisites',
              'environments',
              'supervisors',
              'namespaces',
              'invocation_data'],
 'type': 'object'}

class _Budget:
    def __init__(self):
        self.start = time.monotonic()
        self.nodes = 0
        self.check()

    def check(self):
        now = time.monotonic()
        _need(type(now) in (float, int) and self.start <= now < self.start + 2,
              "DEADLINE")

    def hash(self, raw):
        self.check()
        h = hashlib.sha256()
        for offset in range(0, len(raw), 65536):
            self.check()
            h.update(raw[offset:offset + 65536])
        self.check()
        return h.hexdigest()


class _Parser:
    """Schema-directed recursive descent; caps precede insertion and descent."""
    def __init__(self, raw, budget):
        self.raw, self.budget, self.pos, self.nodes = raw, budget, 0, 0

    def node(self):
        self.budget.check()
        _need(self.nodes < 8192 and self.budget.nodes < 32768, "JSON_NODES")
        self.nodes += 1
        self.budget.nodes += 1

    def ws(self):
        while self.pos < len(self.raw) and self.raw[self.pos] in b" \t\r\n":
            self.budget.check()
            self.pos += 1

    def take(self, c):
        _need(self.pos < len(self.raw) and self.raw[self.pos] == c, "JSON_SYNTAX")
        self.pos += 1

    def string(self, limit):
        start = self.pos
        self.take(34)
        chars = []
        while True:
            self.budget.check()
            _need(self.pos < len(self.raw) and self.pos - start < 24578, "JSON_STRING")
            c = self.raw[self.pos]
            self.pos += 1
            if c == 34:
                return ''.join(chars)
            if c == 92:
                _need(self.pos < len(self.raw), "JSON_STRING")
                c = self.raw[self.pos]
                self.pos += 1
                if c == 117:
                    _need(self.pos + 4 <= len(self.raw), "JSON_STRING")
                    token = self.raw[self.pos:self.pos + 4]
                    _need(all(x in b'0123456789abcdefABCDEF' for x in token), "JSON_STRING")
                    c = int(token, 16)
                    self.pos += 4
                else:
                    _need(c in b'"\\/', "JSON_STRING")
            _need(32 <= c <= 126 and len(chars) < min(limit, 4096), "JSON_STRING")
            _need(self.pos - start < 24578, "JSON_STRING")
            chars.append(chr(c))

    def value(self, schema, depth=0):
        self.node()
        if '$ref' in schema:
            schema = _SCHEMA['$defs'][schema['$ref'].rsplit('/', 1)[1]]
        self.ws()
        _need(self.pos < len(self.raw), "JSON_SYNTAX")
        c = self.raw[self.pos]
        kind = schema.get('type')
        if c in (123, 91):
            _need(depth < 16, "JSON_DEPTH")
            _need(kind == ('object' if c == 123 else 'array'), "SCHEMA_TYPE")
            self.pos += 1
            self.ws()
            if c == 123:
                value = {}
                props = schema['properties']
                if self.pos < len(self.raw) and self.raw[self.pos] != 125:
                    while True:
                        _need(len(value) < 64, "JSON_PROPERTIES")
                        self.node()
                        key = self.string(4096)
                        _need(key not in value, "DUPLICATE_KEY")
                        _need(key in props, "UNKNOWN_FIELD")
                        self.ws()
                        self.take(58)
                        if key == 'requested_verifier_id':
                            self.ws()
                            _need(self.raw[self.pos:self.pos + 4] == b'null',
                                  'TRUST_VERIFIER_UNIMPLEMENTED')
                        value[key] = self.value(props[key], depth + 1)
                        self.ws()
                        if self.pos >= len(self.raw) or self.raw[self.pos] != 44:
                            break
                        self.pos += 1
                        self.ws()
                self.take(125)
                _need(set(schema['required']) <= value.keys(), "MISSING_FIELD")
            else:
                value = []
                if self.pos < len(self.raw) and self.raw[self.pos] != 93:
                    while True:
                        _need(len(value) < schema['maxItems'], "ARRAY_CAP")
                        member = self.value(schema['items'], depth + 1)
                        value.append(member)
                        self.ws()
                        if self.pos >= len(self.raw) or self.raw[self.pos] != 44:
                            break
                        self.pos += 1
                self.take(93)
                _need(len(value) >= schema.get('minItems', 0), "ARRAY_MIN")
        elif c == 34:
            value = self.string(schema.get('maxLength', 4096))
        elif 48 <= c <= 57:
            start = self.pos
            while self.pos < len(self.raw) and 48 <= self.raw[self.pos] <= 57:
                self.budget.check()
                _need(self.pos - start < 10, "INTEGER")
                self.pos += 1
            token = self.raw[start:self.pos]
            _need(len(token) == 1 or token[0] != 48, "INTEGER")
            value = int(token)
            _need(value <= 2147483647, "INTEGER")
        else:
            value = None
            for token, candidate in ((b'true', True), (b'false', False), (b'null', None)):
                if self.raw[self.pos:self.pos + len(token)] == token:
                    self.pos += len(token)
                    value = candidate
                    break
            else:
                raise _Refusal("JSON_SYNTAX")
        expected = {'object': dict, 'array': list, 'integer': int, 'string': str,
                    'null': type(None)}
        if kind:
            _need(type(value) is expected[kind], "SCHEMA_TYPE")
        if 'const' in schema:
            _need(type(value) is type(schema['const']) and value == schema['const'], "CONST")
        if 'enum' in schema:
            _need(any(type(value) is type(x) and value == x for x in schema['enum']), "ENUM")
        if type(value) is int:
            _need(schema.get('minimum', 0) <= value <= schema.get('maximum', 2147483647), "INTEGER")
        if type(value) is str:
            _need(len(value) >= schema.get('minLength', 0), "STRING_LENGTH")
            if 'pattern' in schema:
                _need(re.fullmatch(schema['pattern'], value) is not None, "STRING_PATTERN")
        return value

    def parse(self, schema):
        value = self.value(schema)
        self.ws()
        _need(self.pos == len(self.raw), "JSON_TRAILING")
        return value


def _canonical(value, budget):
    budget.check()
    if type(value) is dict:
        return b'{' + b','.join(_canonical(k, budget) + b':' + _canonical(value[k], budget)
                                for k in sorted(value)) + b'}'
    if type(value) is list:
        return b'[' + b','.join(_canonical(x, budget) for x in value) + b']'
    if type(value) is str:
        return ('"' + value.replace('\\', '\\\\').replace('"', '\\"') + '"').encode('ascii')
    if value is None:
        return b'null'
    if type(value) is bool:
        return b'true' if value else b'false'
    return str(value).encode('ascii')


def _registry(rows):
    result = {}
    for row in rows:
        _need(row['id'] not in result, "DUPLICATE_ID")
        result[row['id']] = row
    return result


def _dag(nodes, edges, budget):
    _need(len(edges) <= 256 and len(set(edges)) == len(edges), "GRAPH_EDGES")
    graph = {n: [] for n in nodes}
    for a, b in edges:
        _need(a != b and a in graph and b in graph, "GRAPH_REF")
        graph[a].append(b)
    active, memo = set(), {}

    def visit(n, level):
        budget.check()
        _need(n not in active and level <= 16, "GRAPH_DEPTH_CYCLE")
        if n in memo:
            return memo[n]
        active.add(n)
        longest = 1
        for child in graph[n]:
            longest = max(longest, 1 + visit(child, level + 1))
        active.remove(n)
        _need(longest <= 16, "GRAPH_DEPTH_CYCLE")
        memo[n] = longest
        return longest

    for n in graph:
        visit(n, 1)


def _validate(m, store, budget):
    specs = _registry(m['blob_specs'])
    inputs = _registry(m['inputs'])
    receipts = _registry(m['receipts'])
    envs = _registry(m['environments'])
    sups = _registry(m['supervisors'])
    namespaces = _registry(m['namespaces'])
    _need(specs.keys() == store.keys(), "STORE_COVERAGE")
    for bid, spec in specs.items():
        _need(len(store[bid]) == spec['bytes'], "BLOB_SIZE")
        _need(budget.hash(store[bid]) == spec['sha256'], "BLOB_DIGEST")
    docs, subjects, referenced = {}, {}, set()
    receipt_total = 0
    for rid, spec in receipts.items():
        budget.check()
        blob = specs[spec['blob_id']]
        _need((spec['bytes'], spec['sha256']) == (blob['bytes'], blob['sha256']), "RECEIPT_INTEGRITY")
        receipt_total += blob['bytes']
        _need(receipt_total <= 1048576, "RECEIPT_TOTAL")
        raw = store[spec['blob_id']]
        # The verifier field is null-only; preserve its dedicated refusal code.
        doc = _Parser(raw, budget).parse(_SCHEMA['$defs']['receipt-document'])
        _need((doc['id'], doc['kind'], doc['architecture']) ==
              (rid, spec['kind'], m['architecture']), "RECEIPT_IDENTITY")
        ids = set()
        for subject in doc['subjects']:
            iid = subject['input_id']
            _need(iid in inputs and iid not in ids, "RECEIPT_SUBJECT")
            ids.add(iid)
            item = inputs[iid]
            ib = specs[item['blob_id']]
            _need((subject['sha256'], subject['bytes'], subject['architecture']) ==
                  (ib['sha256'], ib['bytes'], item['architecture']), "SUBJECT_BINDING")
        payload = specs[doc['payload_blob_id']]
        _need((doc['payload_sha256'], doc['payload_bytes']) ==
              (payload['sha256'], payload['bytes']), "PAYLOAD_BINDING")
        referenced.update((spec['blob_id'], doc['payload_blob_id']))
        docs[rid], subjects[rid] = doc, ids
    required = m['required_receipts']
    _need(len(set(required.values())) == len(required), "REQUIRED_DISTINCT")
    for kind, rid in required.items():
        _need(receipts[rid]['kind'] == kind, "REQUIRED_KIND")
    receipt_edges = []
    for rid, doc in docs.items():
        for child in doc['requires']:
            _need(len(receipt_edges) < 256, 'GRAPH_EDGES')
            receipt_edges.append((rid, child))
    _dag(receipts, receipt_edges, budget)

    def policy(rid, kind, relevant):
        _need(docs[rid]['kind'] == kind and set(relevant) <= subjects[rid], "POLICY_SUBJECT")

    paths, parents, children = set(), {}, {iid: [] for iid in inputs}
    directory_total, directory_edges = 0, 0
    directory_roles = ('namespace-root', 'directory', 'cwd', 'home', 'temp', 'cache', 'runtime-root')
    code_roles = ('h1-executable', 'supervisor-executable', 'native-library', 'managed-assembly')
    for iid, item in inputs.items():
        budget.check()
        label = item['claimed_path']
        _need(label not in paths and '\\' not in label and label.startswith('/') and
              all(c not in ('', '.', '..') and len(c) <= 255 for c in label.split('/')[1:]), "PATH_LABEL")
        paths.add(label)
        policy(item['origin_receipt_id'], docs[item['origin_receipt_id']]['kind'], [iid])
        _need(docs[item['origin_receipt_id']]['kind'] in ('archive-source', 'artifact-origin'), "ORIGIN_KIND")
        referenced.add(item['blob_id'])
        if item['role'] in directory_roles:
            _need(item['kind'] == 'directory-manifest' and item['architecture'] == 'data', "DIRECTORY_ROLE")
            raw = store[item['blob_id']]
            directory_total += len(raw)
            _need(len(raw) <= 16384 and directory_total <= 524288, "DIRECTORY_BYTES")
            doc = _Parser(raw, budget).parse(_SCHEMA['$defs']['directory-document'])
            names, ids = set(), set()
            for child in doc['children']:
                directory_edges += 1
                _need(directory_edges <= 127, "DIRECTORY_EDGES")
                name, cid = child['name'], child['input_id']
                _need(name not in names and name not in ('.', '..') and '/' not in name and
                      '\\' not in name and cid not in ids, "CHILD_NAME")
                names.add(name)
                ids.add(cid)
                _need(cid in inputs and cid != iid and cid not in parents and
                      inputs[cid]['claimed_path'] == label + '/' + name, "CHILD_BINDING")
                parents[cid] = iid
                children[iid].append(cid)
        else:
            _need(item['kind'] == 'regular-file' and item['architecture'] ==
                  (m['architecture'] if item['role'] in code_roles else 'data'), "ROLE_ARCHITECTURE")
    _need(referenced == store.keys(), "UNREFERENCED_BLOB")
    roots = [n['root_input_id'] for n in namespaces.values()]
    _need(len(set(roots)) == len(roots), "DUPLICATE_ROOT")
    for root in roots:
        _need(root in inputs and root not in parents, "ROOT_PARENT")
    for a in roots:
        for b in roots:
            if a != b:
                _need(not inputs[a]['claimed_path'].startswith(inputs[b]['claimed_path'] + '/'), "ROOT_OVERLAP")
    # Iterative forest traversal deliberately has no extra directory-depth16 rule.
    owner = {}
    for nsid, ns in namespaces.items():
        todo = [ns['root_input_id']]
        while todo:
            budget.check()
            iid = todo.pop()
            _need(iid not in owner, "FOREST_CYCLE")
            owner[iid] = nsid
            todo.extend(children[iid])
    _need(owner.keys() == inputs.keys(), "FOREST_REACHABILITY")
    fields = (('root_input_id', 'namespace-root'), ('cwd_input_id', 'cwd'),
              ('home_input_id', 'home'), ('temp_input_id', 'temp'),
              ('cache_input_id', 'cache'), ('runtime_root_input_id', 'runtime-root'))
    for nsid, ns in namespaces.items():
        for field, role in fields:
            _need(inputs[ns[field]]['role'] == role and owner[ns[field]] == nsid, "NAMESPACE_ROLE")
        policy(ns['policy_receipt_id'], 'namespace-policy', [ns[f] for f, _ in fields])
        _need(all(owner[x] == nsid for x in subjects[ns['policy_receipt_id']]),
              'POLICY_NAMESPACE')

    def environment(eid, nsid, executable):
        ns = namespaces[nsid]
        entries = envs[eid]['entries']
        _need(len({e['key'] for e in entries}) == len(entries), "ENV_DUPLICATE")
        allowed = {'HOME': inputs[ns['home_input_id']]['claimed_path'],
                   'TMPDIR': inputs[ns['temp_input_id']]['claimed_path'],
                   'LANG': 'C', 'LC_ALL': 'C', 'TZ': 'UTC'}
        for entry in entries:
            _need(entry['value'] == allowed[entry['key']], "ENV_VALUE")
            relevant = [executable]
            if entry['key'] in ('HOME', 'TMPDIR'):
                relevant.append(ns['home_input_id' if entry['key'] == 'HOME' else 'temp_input_id'])
            policy(entry['justification_receipt_id'], 'environment-source', relevant)
            _need(all(owner[x] == nsid for x in subjects[entry['justification_receipt_id']]), "ENV_NAMESPACE")

    used_envs = set()
    for sup in sups.values():
        nsid, iid = sup['namespace_id'], sup['executable_input_id']
        _need(nsid in namespaces and owner[iid] == nsid and
              inputs[iid]['role'] == 'supervisor-executable', "SUPERVISOR_ROLE")
        policy(sup['policy_receipt_id'], 'supervisor-policy', [iid])
        _need(all(owner[x] == nsid for x in subjects[sup['policy_receipt_id']]), "SUPERVISOR_NAMESPACE")
        environment(sup['environment_id'], nsid, iid)
        used_envs.add(sup['environment_id'])
    inv = m['invocation_data']
    ns, sup = namespaces[inv['namespace_id']], sups[inv['supervisor_id']]
    iid = inv['executable_input_id']
    _need(inputs[iid]['role'] == 'h1-executable' and owner[iid] == inv['namespace_id'] and
          inv['argv'][0] == inputs[iid]['claimed_path'] and
          inv['cwd_input_id'] == ns['cwd_input_id'] and
          sup['namespace_id'] == inv['namespace_id'], "INVOCATION")
    environment(inv['environment_id'], inv['namespace_id'], iid)
    used_envs.add(inv['environment_id'])
    # Unused environment entries still have duplicate/value/kind/reference checks;
    # their HOME/TMPDIR must identify one coherent declared namespace.
    for eid in envs.keys() - used_envs:
        entries = envs[eid]['entries']
        _need(len({e['key'] for e in entries}) == len(entries), "ENV_DUPLICATE")
        for entry in entries:
            policy(entry['justification_receipt_id'], 'environment-source', [])
        candidates = []
        for nsid, ns in namespaces.items():
            allowed = {'HOME': inputs[ns['home_input_id']]['claimed_path'],
                       'TMPDIR': inputs[ns['temp_input_id']]['claimed_path'],
                       'LANG': 'C', 'LC_ALL': 'C', 'TZ': 'UTC'}
            if all(e['value'] == allowed[e['key']] and
                   all(owner[x] == nsid for x in subjects[e['justification_receipt_id']]) for e in entries):
                candidates.append(nsid)
        _need(bool(candidates), "ENV_NAMESPACE")
    edges = []
    for edge in m['prerequisites']:
        a, b = edge['from_input_id'], edge['to_input_id']
        policy(edge['condition_receipt_id'], 'condition', [a, b])
        edges.append((a, b))
    _dag(inputs, edges, budget)


def preflight(manifest_bytes: bytes, supplied_blobs: tuple[tuple[str, bytes], ...]) -> Result:
    """Validate supplied static data only. Labels are never opened or resolved."""
    try:
        _need(type(manifest_bytes) is bytes and type(supplied_blobs) is tuple, "API_TYPE")
        _need(len(manifest_bytes) <= 262144 and len(supplied_blobs) <= 256, "API_CAP")
        total = 0
        # First pass has no copying, hashing or calls on foreign objects.
        for pair in supplied_blobs:
            _need(type(pair) is tuple, "API_TYPE")
            _need(len(pair) == 2, "API_PAIR")
            bid, raw = pair
            _need(type(bid) is str and type(raw) is bytes, "API_TYPE")
            _need(len(bid) <= 64 and len(raw) <= 16777216, "API_CAP")
            total += len(raw)
            _need(total <= 33554432, "API_TOTAL")
        budget = _Budget()
        store = {}
        for bid, raw in supplied_blobs:
            _need(re.fullmatch(r'b:[a-z0-9][a-z0-9._-]{0,61}', bid) is not None, "BLOB_ID")
            _need(bid not in store, "DUPLICATE_BLOB")
            store[bid] = raw
        m = _Parser(manifest_bytes, budget).parse(_SCHEMA)
        identity = {k: v for k, v in m.items() if k != 'input_set_id'}
        _need(budget.hash(_DOMAIN + _canonical(identity, budget)) == m['input_set_id'], "INPUT_SET_ID")
        _validate(m, store, budget)
        budget.check()
        return Result('VALIDATED_STATIC_INPUTS_UNQUALIFIED')
    except _Refusal as error:
        code = error.args[0] if error.args else None
        return Result('REFUSED', code if type(code) is str and code in _ERROR_CODES
                      else 'INTERNAL_REFUSAL')
    except Exception:
        return Result('REFUSED', 'INTERNAL_REFUSAL')
