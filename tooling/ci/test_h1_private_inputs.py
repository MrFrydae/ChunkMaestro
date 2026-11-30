"""Production-boundary tests; embedded inert fixture, no SDK or native execution."""
import builtins
import copy
import hashlib
import io
import json
import os
import pathlib
import random
import socket
import subprocess
import sys
import unittest
from unittest.mock import patch

import h1_private_inputs as h


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(',', ':'), ensure_ascii=True).encode('ascii')


def bind(m):
    m['input_set_id'] = hashlib.sha256(h._DOMAIN + canonical(
        {k: v for k, v in m.items() if k != 'input_set_id'})).hexdigest()
    return canonical(m)


# Copied as inert data from the sealed v2 fixture; not an executable candidate.
_MANIFEST = {'architecture': 'x86_64',
 'blob_specs': [{'bytes': 33,
                 'id': 'b:app',
                 'sha256': '6472ec45efc7bbeb1d40a86f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9'},
                {'bytes': 26,
                 'id': 'b:empty',
                 'sha256': '9c385cd8a280a8e70471574285ce752092d138d7826b281ecdd1355de8174192'},
                {'bytes': 76,
                 'id': 'b:opaque-claim',
                 'sha256': 'f4b3da82ae3e9c375be5ce5befcbcff6a2c3657b38c17ae8129da792695f5666'},
                {'bytes': 1340,
                 'id': 'b:receipt-archive-source',
                 'sha256': 'aa1007939fe6a1e9ad1aa6fcd66088db5c7a67e8b3dd86cdfbcaa1398d9c2de8'},
                {'bytes': 1348,
                 'id': 'b:receipt-environment-source',
                 'sha256': '5104c0241275fab509181f7eb30c13d6a5e0fc244c93fc8a2187906150912e47'},
                {'bytes': 1370,
                 'id': 'b:receipt-independent-dependency-design',
                 'sha256': 'b240a0e41e714774444dcd990d31f71024264a4f61b42c60eeba7f002844d6b4'},
                {'bytes': 1340,
                 'id': 'b:receipt-independent-f1',
                 'sha256': 'b6790839e0f798cba34042df9ce3116ddb487b6136c1ed6b0dca3f7600d262ce'},
                {'bytes': 1366,
                 'id': 'b:receipt-independent-security-design',
                 'sha256': '95ce16f3d9266b82799869411dfeda9c7d2e1bb5fc3f97293e61a3f1002d24cc'},
                {'bytes': 1344,
                 'id': 'b:receipt-namespace-policy',
                 'sha256': '43adbe66564077f5ffcf92507621a5376edfc0107ff368db9e9eeaafc910ffeb'},
                {'bytes': 1330,
                 'id': 'b:receipt-os-kernel',
                 'sha256': 'ebc0b5843d48e5a412d6dd841c10d39c6ba1de9085bb78ca919328de8c8f6889'},
                {'bytes': 1346,
                 'id': 'b:receipt-supervisor-policy',
                 'sha256': '98ea2a9ec6fbc07d97ff994b2152be67bba916c80a6535e4a18cee7bf9eed503'},
                {'bytes': 1346,
                 'id': 'b:receipt-toolchain-imports',
                 'sha256': '8d249308cf01ad5028d1993561463f4ae8a1eb32d2c38e979d456a3936c3124f'},
                {'bytes': 211,
                 'id': 'b:root',
                 'sha256': '07e5c9a7f198f784b2d6812f8890eda140838dfb2f2239f93b58ab40f404ea77'},
                {'bytes': 107,
                 'id': 'b:runtime',
                 'sha256': '2a1ae93244a7882f86471faab07b826cfa328e09ef66e3737821031037da7a07'},
                {'bytes': 44,
                 'id': 'b:supervisor',
                 'sha256': '2581abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21a162337c225660'}],
 'eligibleFINAL': False,
 'environments': [{'entries': [{'justification_receipt_id': 'r:environment-source',
                                'key': 'HOME',
                                'value': '/h1/home'},
                               {'justification_receipt_id': 'r:environment-source',
                                'key': 'TMPDIR',
                                'value': '/h1/temp'},
                               {'justification_receipt_id': 'r:environment-source',
                                'key': 'LANG',
                                'value': 'C'},
                               {'justification_receipt_id': 'r:environment-source',
                                'key': 'LC_ALL',
                                'value': 'C'},
                               {'justification_receipt_id': 'r:environment-source',
                                'key': 'TZ',
                                'value': 'UTC'}],
                   'id': 'e:one'}],
 'input_set_id': '19bf468cc0f0725be203d8683e25be11bb88f925a66da99bbac538acaa974855',
 'inputs': [{'architecture': 'data',
             'blob_id': 'b:root',
             'claimed_path': '/h1',
             'id': 'i:root',
             'kind': 'directory-manifest',
             'origin_receipt_id': 'r:archive-source',
             'role': 'namespace-root'},
            {'architecture': 'data',
             'blob_id': 'b:empty',
             'claimed_path': '/h1/cwd',
             'id': 'i:cwd',
             'kind': 'directory-manifest',
             'origin_receipt_id': 'r:archive-source',
             'role': 'cwd'},
            {'architecture': 'data',
             'blob_id': 'b:empty',
             'claimed_path': '/h1/home',
             'id': 'i:home',
             'kind': 'directory-manifest',
             'origin_receipt_id': 'r:archive-source',
             'role': 'home'},
            {'architecture': 'data',
             'blob_id': 'b:empty',
             'claimed_path': '/h1/temp',
             'id': 'i:temp',
             'kind': 'directory-manifest',
             'origin_receipt_id': 'r:archive-source',
             'role': 'temp'},
            {'architecture': 'data',
             'blob_id': 'b:empty',
             'claimed_path': '/h1/cache',
             'id': 'i:cache',
             'kind': 'directory-manifest',
             'origin_receipt_id': 'r:archive-source',
             'role': 'cache'},
            {'architecture': 'data',
             'blob_id': 'b:runtime',
             'claimed_path': '/h1/runtime',
             'id': 'i:runtime',
             'kind': 'directory-manifest',
             'origin_receipt_id': 'r:archive-source',
             'role': 'runtime-root'},
            {'architecture': 'x86_64',
             'blob_id': 'b:app',
             'claimed_path': '/h1/runtime/app',
             'id': 'i:app',
             'kind': 'regular-file',
             'origin_receipt_id': 'r:archive-source',
             'role': 'h1-executable'},
            {'architecture': 'x86_64',
             'blob_id': 'b:supervisor',
             'claimed_path': '/h1/runtime/supervisor',
             'id': 'i:supervisor',
             'kind': 'regular-file',
             'origin_receipt_id': 'r:archive-source',
             'role': 'supervisor-executable'}],
 'invocation_data': {'argv': ['/h1/runtime/app'],
                     'cwd_input_id': 'i:cwd',
                     'environment_id': 'e:one',
                     'executable_input_id': 'i:app',
                     'namespace_id': 'n:one',
                     'supervisor_id': 's:one'},
 'namespaces': [{'cache_input_id': 'i:cache',
                 'cwd_input_id': 'i:cwd',
                 'home_input_id': 'i:home',
                 'id': 'n:one',
                 'policy_receipt_id': 'r:namespace-policy',
                 'root_input_id': 'i:root',
                 'runtime_root_input_id': 'i:runtime',
                 'temp_input_id': 'i:temp'}],
 'policy_id': '0d2f27181b7f2166d2b5192f86331d4769a03993970320c600637e404dc2621a',
 'prerequisites': [],
 'receipts': [{'blob_id': 'b:receipt-archive-source',
               'bytes': 1340,
               'id': 'r:archive-source',
               'kind': 'archive-source',
               'sha256': 'aa1007939fe6a1e9ad1aa6fcd66088db5c7a67e8b3dd86cdfbcaa1398d9c2de8'},
              {'blob_id': 'b:receipt-toolchain-imports',
               'bytes': 1346,
               'id': 'r:toolchain-imports',
               'kind': 'toolchain-imports',
               'sha256': '8d249308cf01ad5028d1993561463f4ae8a1eb32d2c38e979d456a3936c3124f'},
              {'blob_id': 'b:receipt-os-kernel',
               'bytes': 1330,
               'id': 'r:os-kernel',
               'kind': 'os-kernel',
               'sha256': 'ebc0b5843d48e5a412d6dd841c10d39c6ba1de9085bb78ca919328de8c8f6889'},
              {'blob_id': 'b:receipt-independent-f1',
               'bytes': 1340,
               'id': 'r:independent-f1',
               'kind': 'independent-f1',
               'sha256': 'b6790839e0f798cba34042df9ce3116ddb487b6136c1ed6b0dca3f7600d262ce'},
              {'blob_id': 'b:receipt-independent-security-design',
               'bytes': 1366,
               'id': 'r:independent-security-design',
               'kind': 'independent-security-design',
               'sha256': '95ce16f3d9266b82799869411dfeda9c7d2e1bb5fc3f97293e61a3f1002d24cc'},
              {'blob_id': 'b:receipt-independent-dependency-design',
               'bytes': 1370,
               'id': 'r:independent-dependency-design',
               'kind': 'independent-dependency-design',
               'sha256': 'b240a0e41e714774444dcd990d31f71024264a4f61b42c60eeba7f002844d6b4'},
              {'blob_id': 'b:receipt-environment-source',
               'bytes': 1348,
               'id': 'r:environment-source',
               'kind': 'environment-source',
               'sha256': '5104c0241275fab509181f7eb30c13d6a5e0fc244c93fc8a2187906150912e47'},
              {'blob_id': 'b:receipt-namespace-policy',
               'bytes': 1344,
               'id': 'r:namespace-policy',
               'kind': 'namespace-policy',
               'sha256': '43adbe66564077f5ffcf92507621a5376edfc0107ff368db9e9eeaafc910ffeb'},
              {'blob_id': 'b:receipt-supervisor-policy',
               'bytes': 1346,
               'id': 'r:supervisor-policy',
               'kind': 'supervisor-policy',
               'sha256': '98ea2a9ec6fbc07d97ff994b2152be67bba916c80a6535e4a18cee7bf9eed503'}],
 'required_receipts': {'archive-source': 'r:archive-source',
                       'environment-source': 'r:environment-source',
                       'independent-dependency-design': 'r:independent-dependency-design',
                       'independent-f1': 'r:independent-f1',
                       'independent-security-design': 'r:independent-security-design',
                       'namespace-policy': 'r:namespace-policy',
                       'os-kernel': 'r:os-kernel',
                       'supervisor-policy': 'r:supervisor-policy',
                       'toolchain-imports': 'r:toolchain-imports'},
 'runtime_pin': None,
 'schema': 2,
 'source_head_claim': 'f64bc169f3b9ebed6ba193d9f4f751975217f1bc',
 'source_tree_claim': 'e7f5e73af879675165207932b23739c61311d5c5',
 'stage': 'MEMORY_ONLY_STATIC_PREFLIGHT',
 'supervisors': [{'environment_id': 'e:one',
                  'executable_input_id': 'i:supervisor',
                  'id': 's:one',
                  'namespace_id': 'n:one',
                  'policy_receipt_id': 'r:supervisor-policy'}]}
_BLOBS = {'b:app': b'INERT FIXTURE: not an executable\n',
 'b:empty': b'{"children":[],"schema":2}',
 'b:opaque-claim': b'SYNTHETIC UNVERIFIED PAYLOAD; no authentic receipt, source or runtime proof.',
 'b:receipt-archive-source': b'{"architecture":"x86_64","id":"r:archive-source","kind":"archive-sou'
                             b'rce","payload_blob_id":"b:opaque-claim","payload_bytes":76,"payload_'
                             b'sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c3657b38c17ae8129da792695'
                             b'f5666","requested_verifier_id":null,"requires":[],"schema":2,"subjec'
                             b'ts":[{"architecture":"data","bytes":211,"input_id":"i:root","sha256"'
                             b':"07e5c9a7f198f784b2d6812f8890eda140838dfb2f2239f93b58ab40f404ea77"}'
                             b',{"architecture":"data","bytes":26,"input_id":"i:cwd","sha256":"9c38'
                             b'5cd8a280a8e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"arc'
                             b'hitecture":"data","bytes":26,"input_id":"i:home","sha256":"9c385cd8a'
                             b'280a8e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"architec'
                             b'ture":"data","bytes":26,"input_id":"i:temp","sha256":"9c385cd8a280a8'
                             b'e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"architecture"'
                             b':"data","bytes":26,"input_id":"i:cache","sha256":"9c385cd8a280a8e704'
                             b'71574285ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"da'
                             b'ta","bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882f864'
                             b'71faab07b826cfa328e09ef66e3737821031037da7a07"},{"architecture":"x86'
                             b'_64","bytes":33,"input_id":"i:app","sha256":"6472ec45efc7bbeb1d40a86'
                             b'f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"architecture":"x86_64"'
                             b',"bytes":44,"input_id":"i:supervisor","sha256":"2581abf7f67067256b3d'
                             b'67424da6627e7a7c8a82285b7ccf21a162337c225660"}]}',
 'b:receipt-environment-source': b'{"architecture":"x86_64","id":"r:environment-source","kind":"env'
                                 b'ironment-source","payload_blob_id":"b:opaque-claim","payload_byt'
                                 b'es":76,"payload_sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c3657'
                                 b'b38c17ae8129da792695f5666","requested_verifier_id":null,"require'
                                 b's":[],"schema":2,"subjects":[{"architecture":"data","bytes":211,'
                                 b'"input_id":"i:root","sha256":"07e5c9a7f198f784b2d6812f8890eda140'
                                 b'838dfb2f2239f93b58ab40f404ea77"},{"architecture":"data","bytes":'
                                 b'26,"input_id":"i:cwd","sha256":"9c385cd8a280a8e70471574285ce7520'
                                 b'92d138d7826b281ecdd1355de8174192"},{"architecture":"data","bytes'
                                 b'":26,"input_id":"i:home","sha256":"9c385cd8a280a8e70471574285ce7'
                                 b'52092d138d7826b281ecdd1355de8174192"},{"architecture":"data","by'
                                 b'tes":26,"input_id":"i:temp","sha256":"9c385cd8a280a8e70471574285'
                                 b'ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"data",'
                                 b'"bytes":26,"input_id":"i:cache","sha256":"9c385cd8a280a8e7047157'
                                 b'4285ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"da'
                                 b'ta","bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882'
                                 b'f86471faab07b826cfa328e09ef66e3737821031037da7a07"},{"architectu'
                                 b're":"x86_64","bytes":33,"input_id":"i:app","sha256":"6472ec45efc'
                                 b'7bbeb1d40a86f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"archit'
                                 b'ecture":"x86_64","bytes":44,"input_id":"i:supervisor","sha256":"'
                                 b'2581abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21a162337c225660'
                                 b'"}]}',
 'b:receipt-independent-dependency-design': b'{"architecture":"x86_64","id":"r:independent-depende'
                                            b'ncy-design","kind":"independent-dependency-design","'
                                            b'payload_blob_id":"b:opaque-claim","payload_bytes":76'
                                            b',"payload_sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a'
                                            b'2c3657b38c17ae8129da792695f5666","requested_verifier'
                                            b'_id":null,"requires":[],"schema":2,"subjects":[{"arc'
                                            b'hitecture":"data","bytes":211,"input_id":"i:root","s'
                                            b'ha256":"07e5c9a7f198f784b2d6812f8890eda140838dfb2f22'
                                            b'39f93b58ab40f404ea77"},{"architecture":"data","bytes'
                                            b'":26,"input_id":"i:cwd","sha256":"9c385cd8a280a8e704'
                                            b'71574285ce752092d138d7826b281ecdd1355de8174192"},{"a'
                                            b'rchitecture":"data","bytes":26,"input_id":"i:home","'
                                            b'sha256":"9c385cd8a280a8e70471574285ce752092d138d7826'
                                            b'b281ecdd1355de8174192"},{"architecture":"data","byte'
                                            b's":26,"input_id":"i:temp","sha256":"9c385cd8a280a8e7'
                                            b'0471574285ce752092d138d7826b281ecdd1355de8174192"},{'
                                            b'"architecture":"data","bytes":26,"input_id":"i:cache'
                                            b'","sha256":"9c385cd8a280a8e70471574285ce752092d138d7'
                                            b'826b281ecdd1355de8174192"},{"architecture":"data","b'
                                            b'ytes":107,"input_id":"i:runtime","sha256":"2a1ae9324'
                                            b'4a7882f86471faab07b826cfa328e09ef66e3737821031037da7'
                                            b'a07"},{"architecture":"x86_64","bytes":33,"input_id"'
                                            b':"i:app","sha256":"6472ec45efc7bbeb1d40a86f71ddb75c5'
                                            b'b12a4bb3a2d99332e13d9ad47b45df9"},{"architecture":"x'
                                            b'86_64","bytes":44,"input_id":"i:supervisor","sha256"'
                                            b':"2581abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21'
                                            b'a162337c225660"}]}',
 'b:receipt-independent-f1': b'{"architecture":"x86_64","id":"r:independent-f1","kind":"independent'
                             b'-f1","payload_blob_id":"b:opaque-claim","payload_bytes":76,"payload_'
                             b'sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c3657b38c17ae8129da792695'
                             b'f5666","requested_verifier_id":null,"requires":[],"schema":2,"subjec'
                             b'ts":[{"architecture":"data","bytes":211,"input_id":"i:root","sha256"'
                             b':"07e5c9a7f198f784b2d6812f8890eda140838dfb2f2239f93b58ab40f404ea77"}'
                             b',{"architecture":"data","bytes":26,"input_id":"i:cwd","sha256":"9c38'
                             b'5cd8a280a8e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"arc'
                             b'hitecture":"data","bytes":26,"input_id":"i:home","sha256":"9c385cd8a'
                             b'280a8e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"architec'
                             b'ture":"data","bytes":26,"input_id":"i:temp","sha256":"9c385cd8a280a8'
                             b'e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"architecture"'
                             b':"data","bytes":26,"input_id":"i:cache","sha256":"9c385cd8a280a8e704'
                             b'71574285ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"da'
                             b'ta","bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882f864'
                             b'71faab07b826cfa328e09ef66e3737821031037da7a07"},{"architecture":"x86'
                             b'_64","bytes":33,"input_id":"i:app","sha256":"6472ec45efc7bbeb1d40a86'
                             b'f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"architecture":"x86_64"'
                             b',"bytes":44,"input_id":"i:supervisor","sha256":"2581abf7f67067256b3d'
                             b'67424da6627e7a7c8a82285b7ccf21a162337c225660"}]}',
 'b:receipt-independent-security-design': b'{"architecture":"x86_64","id":"r:independent-securit'
                                          b'y-design","kind":"independent-security-design","payl'
                                          b'oad_blob_id":"b:opaque-claim","payload_bytes":76,"pa'
                                          b'yload_sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c36'
                                          b'57b38c17ae8129da792695f5666","requested_verifier_id"'
                                          b':null,"requires":[],"schema":2,"subjects":[{"archite'
                                          b'cture":"data","bytes":211,"input_id":"i:root","sha25'
                                          b'6":"07e5c9a7f198f784b2d6812f8890eda140838dfb2f2239f9'
                                          b'3b58ab40f404ea77"},{"architecture":"data","bytes":26'
                                          b',"input_id":"i:cwd","sha256":"9c385cd8a280a8e7047157'
                                          b'4285ce752092d138d7826b281ecdd1355de8174192"},{"archi'
                                          b'tecture":"data","bytes":26,"input_id":"i:home","sha2'
                                          b'56":"9c385cd8a280a8e70471574285ce752092d138d7826b281'
                                          b'ecdd1355de8174192"},{"architecture":"data","bytes":2'
                                          b'6,"input_id":"i:temp","sha256":"9c385cd8a280a8e70471'
                                          b'574285ce752092d138d7826b281ecdd1355de8174192"},{"arc'
                                          b'hitecture":"data","bytes":26,"input_id":"i:cache","s'
                                          b'ha256":"9c385cd8a280a8e70471574285ce752092d138d7826b'
                                          b'281ecdd1355de8174192"},{"architecture":"data","bytes'
                                          b'":107,"input_id":"i:runtime","sha256":"2a1ae93244a78'
                                          b'82f86471faab07b826cfa328e09ef66e3737821031037da7a07"'
                                          b'},{"architecture":"x86_64","bytes":33,"input_id":"i:'
                                          b'app","sha256":"6472ec45efc7bbeb1d40a86f71ddb75c5b12a'
                                          b'4bb3a2d99332e13d9ad47b45df9"},{"architecture":"x86_6'
                                          b'4","bytes":44,"input_id":"i:supervisor","sha256":"25'
                                          b'81abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21a162'
                                          b'337c225660"}]}',
 'b:receipt-namespace-policy': b'{"architecture":"x86_64","id":"r:namespace-policy","kind":"names'
                               b'pace-policy","payload_blob_id":"b:opaque-claim","payload_bytes":'
                               b'76,"payload_sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c3657b38c'
                               b'17ae8129da792695f5666","requested_verifier_id":null,"requires":['
                               b'],"schema":2,"subjects":[{"architecture":"data","bytes":211,"inp'
                               b'ut_id":"i:root","sha256":"07e5c9a7f198f784b2d6812f8890eda140838d'
                               b'fb2f2239f93b58ab40f404ea77"},{"architecture":"data","bytes":26,"'
                               b'input_id":"i:cwd","sha256":"9c385cd8a280a8e70471574285ce752092d1'
                               b'38d7826b281ecdd1355de8174192"},{"architecture":"data","bytes":26'
                               b',"input_id":"i:home","sha256":"9c385cd8a280a8e70471574285ce75209'
                               b'2d138d7826b281ecdd1355de8174192"},{"architecture":"data","bytes"'
                               b':26,"input_id":"i:temp","sha256":"9c385cd8a280a8e70471574285ce75'
                               b'2092d138d7826b281ecdd1355de8174192"},{"architecture":"data","byt'
                               b'es":26,"input_id":"i:cache","sha256":"9c385cd8a280a8e70471574285'
                               b'ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"data",'
                               b'"bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882f864'
                               b'71faab07b826cfa328e09ef66e3737821031037da7a07"},{"architecture":'
                               b'"x86_64","bytes":33,"input_id":"i:app","sha256":"6472ec45efc7bbe'
                               b'b1d40a86f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"architectu'
                               b're":"x86_64","bytes":44,"input_id":"i:supervisor","sha256":"2581'
                               b'abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21a162337c225660"}]}',
 'b:receipt-os-kernel': b'{"architecture":"x86_64","id":"r:os-kernel","kind":"os-kernel","payload_'
                        b'blob_id":"b:opaque-claim","payload_bytes":76,"payload_sha256":"f4b3da82a'
                        b'e3e9c375be5ce5befcbcff6a2c3657b38c17ae8129da792695f5666","requested_veri'
                        b'fier_id":null,"requires":[],"schema":2,"subjects":[{"architecture":"data'
                        b'","bytes":211,"input_id":"i:root","sha256":"07e5c9a7f198f784b2d6812f8890'
                        b'eda140838dfb2f2239f93b58ab40f404ea77"},{"architecture":"data","bytes":26'
                        b',"input_id":"i:cwd","sha256":"9c385cd8a280a8e70471574285ce752092d138d782'
                        b'6b281ecdd1355de8174192"},{"architecture":"data","bytes":26,"input_id":"i'
                        b':home","sha256":"9c385cd8a280a8e70471574285ce752092d138d7826b281ecdd1355'
                        b'de8174192"},{"architecture":"data","bytes":26,"input_id":"i:temp","sha25'
                        b'6":"9c385cd8a280a8e70471574285ce752092d138d7826b281ecdd1355de8174192"},{'
                        b'"architecture":"data","bytes":26,"input_id":"i:cache","sha256":"9c385cd8'
                        b'a280a8e70471574285ce752092d138d7826b281ecdd1355de8174192"},{"architectur'
                        b'e":"data","bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882f8'
                        b'6471faab07b826cfa328e09ef66e3737821031037da7a07"},{"architecture":"x86_6'
                        b'4","bytes":33,"input_id":"i:app","sha256":"6472ec45efc7bbeb1d40a86f71ddb'
                        b'75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"architecture":"x86_64","bytes":4'
                        b'4,"input_id":"i:supervisor","sha256":"2581abf7f67067256b3d67424da6627e7a'
                        b'7c8a82285b7ccf21a162337c225660"}]}',
 'b:receipt-supervisor-policy': b'{"architecture":"x86_64","id":"r:supervisor-policy","kind":"supe'
                                b'rvisor-policy","payload_blob_id":"b:opaque-claim","payload_bytes'
                                b'":76,"payload_sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c3657b3'
                                b'8c17ae8129da792695f5666","requested_verifier_id":null,"requires"'
                                b':[],"schema":2,"subjects":[{"architecture":"data","bytes":211,"i'
                                b'nput_id":"i:root","sha256":"07e5c9a7f198f784b2d6812f8890eda14083'
                                b'8dfb2f2239f93b58ab40f404ea77"},{"architecture":"data","bytes":26'
                                b',"input_id":"i:cwd","sha256":"9c385cd8a280a8e70471574285ce752092'
                                b'd138d7826b281ecdd1355de8174192"},{"architecture":"data","bytes":'
                                b'26,"input_id":"i:home","sha256":"9c385cd8a280a8e70471574285ce752'
                                b'092d138d7826b281ecdd1355de8174192"},{"architecture":"data","byte'
                                b's":26,"input_id":"i:temp","sha256":"9c385cd8a280a8e70471574285ce'
                                b'752092d138d7826b281ecdd1355de8174192"},{"architecture":"data","b'
                                b'ytes":26,"input_id":"i:cache","sha256":"9c385cd8a280a8e704715742'
                                b'85ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"data'
                                b'","bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882f8'
                                b'6471faab07b826cfa328e09ef66e3737821031037da7a07"},{"architecture'
                                b'":"x86_64","bytes":33,"input_id":"i:app","sha256":"6472ec45efc7b'
                                b'beb1d40a86f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"architec'
                                b'ture":"x86_64","bytes":44,"input_id":"i:supervisor","sha256":"25'
                                b'81abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21a162337c225660"}'
                                b']}',
 'b:receipt-toolchain-imports': b'{"architecture":"x86_64","id":"r:toolchain-imports","kind":"tool'
                                b'chain-imports","payload_blob_id":"b:opaque-claim","payload_bytes'
                                b'":76,"payload_sha256":"f4b3da82ae3e9c375be5ce5befcbcff6a2c3657b3'
                                b'8c17ae8129da792695f5666","requested_verifier_id":null,"requires"'
                                b':[],"schema":2,"subjects":[{"architecture":"data","bytes":211,"i'
                                b'nput_id":"i:root","sha256":"07e5c9a7f198f784b2d6812f8890eda14083'
                                b'8dfb2f2239f93b58ab40f404ea77"},{"architecture":"data","bytes":26'
                                b',"input_id":"i:cwd","sha256":"9c385cd8a280a8e70471574285ce752092'
                                b'd138d7826b281ecdd1355de8174192"},{"architecture":"data","bytes":'
                                b'26,"input_id":"i:home","sha256":"9c385cd8a280a8e70471574285ce752'
                                b'092d138d7826b281ecdd1355de8174192"},{"architecture":"data","byte'
                                b's":26,"input_id":"i:temp","sha256":"9c385cd8a280a8e70471574285ce'
                                b'752092d138d7826b281ecdd1355de8174192"},{"architecture":"data","b'
                                b'ytes":26,"input_id":"i:cache","sha256":"9c385cd8a280a8e704715742'
                                b'85ce752092d138d7826b281ecdd1355de8174192"},{"architecture":"data'
                                b'","bytes":107,"input_id":"i:runtime","sha256":"2a1ae93244a7882f8'
                                b'6471faab07b826cfa328e09ef66e3737821031037da7a07"},{"architecture'
                                b'":"x86_64","bytes":33,"input_id":"i:app","sha256":"6472ec45efc7b'
                                b'beb1d40a86f71ddb75c5b12a4bb3a2d99332e13d9ad47b45df9"},{"architec'
                                b'ture":"x86_64","bytes":44,"input_id":"i:supervisor","sha256":"25'
                                b'81abf7f67067256b3d67424da6627e7a7c8a82285b7ccf21a162337c225660"}'
                                b']}',
 'b:root': b'{"children":[{"input_id":"i:cwd","name":"cwd"},{"input_id":"i:home","name":"home"},{'
           b'"input_id":"i:temp","name":"temp"},{"input_id":"i:cache","name":"cache"},{"input_id"'
           b':"i:runtime","name":"runtime"}],"schema":2}',
 'b:runtime': b'{"children":[{"input_id":"i:app","name":"app"},{"input_id":"i:supervisor","name"'
              b':"supervisor"}],"schema":2}',
 'b:supervisor': b'INERT FIXTURE: no supervisor implementation\n'}
_VECTORS = {'domain_hex': '4368756e6b4d61657374726f2f48312f707269766174652d696e7075742f763200', 'positive_primitives': [{'name': 'sorted-whitespace-escaped-ascii', 'raw_hex': '207b202262223a20225c7530303631222c202261223a2031207d200a', 'canonical_hex': '7b2261223a312c2262223a2261227d', 'domain_digest': 'd34934044f4ab282b0d310b026b8a3a459ea91819ac221294047d207ed1be749', 'scope': 'Canonical primitive vector, NOT a valid full preflight manifest'}, {'name': 'quote-backslash-solidus', 'raw_hex': '7b2273223a2271756f74655c2220736c6173685c2f206261636b736c6173685c5c227d', 'canonical_hex': '7b2273223a2271756f74655c2220736c6173682f206261636b736c6173685c5c227d', 'domain_digest': '4a6bcbc7dd4d5a8eb0c035c0d3f0d790866cacc7876beb4c49614efd6a16cd43', 'scope': 'Canonical primitive vector, NOT a valid full preflight manifest'}, {'name': 'literal-ascii', 'raw_hex': '7b2261223a312c2262223a2261227d', 'canonical_hex': '7b2261223a312c2262223a2261227d', 'domain_digest': 'd34934044f4ab282b0d310b026b8a3a459ea91819ac221294047d207ed1be749', 'scope': 'Canonical primitive vector, NOT a valid full preflight manifest'}, {'name': 'scalars', 'raw_hex': '7b226e223a6e756c6c2c2274223a747275652c2266223a66616c73652c227a223a307d', 'canonical_hex': '7b2266223a66616c73652c226e223a6e756c6c2c2274223a747275652c227a223a307d', 'domain_digest': '2687b983e6f47e499e508c4603534db7a868e4181dd7b1951ddeadfa1d26cfa5', 'scope': 'Canonical primitive vector, NOT a valid full preflight manifest'}, {'name': 'top-only-self-field-exclusion', 'value': {'a': 0, 'input_set_id': '0000000000000000000000000000000000000000000000000000000000000000', 'z': False}, 'canonical_without_self_hex': '7b2261223a302c227a223a66616c73657d', 'domain_digest': 'f9c324822d0c40b0863a48805960c697ef40892e0d0ae9faaf9295fb3b2782ac', 'scope': 'Primitive, not admission'}], 'negative_primitives': [{'name': 'literal-nonascii', 'raw_hex': '7b2273223a22c3a9227d', 'expected': 'REFUSED'}, {'name': 'escaped-nonascii', 'raw_hex': '7b2273223a225c7530306539227d', 'expected': 'REFUSED'}, {'name': 'surrogate', 'raw_hex': '7b2273223a225c7564383030227d', 'expected': 'REFUSED'}, {'name': 'negative-zero', 'raw_hex': '7b2261223a2d307d', 'expected': 'REFUSED'}, {'name': 'float', 'raw_hex': '7b2261223a312e307d', 'expected': 'REFUSED'}, {'name': 'exponent', 'raw_hex': '7b2261223a3165307d', 'expected': 'REFUSED'}, {'name': 'nan', 'raw_hex': '7b2261223a4e614e7d', 'expected': 'REFUSED'}, {'name': 'infinity', 'raw_hex': '7b2261223a496e66696e6974797d', 'expected': 'REFUSED'}, {'name': 'duplicate-decoded-key', 'raw_hex': '7b2261223a312c225c7530303631223a327d', 'expected': 'REFUSED'}, {'name': 'integer-too-large', 'raw_hex': '7b2261223a323134373438333634387d', 'expected': 'REFUSED'}, {'name': 'integer-token-too-long', 'raw_hex': '7b2261223a31303030303030303030307d', 'expected': 'REFUSED'}, {'name': 'control-character', 'raw_hex': '7b2273223a225c6e227d', 'expected': 'REFUSED'}, {'name': 'bom', 'raw_hex': 'efbbbf7b7d', 'expected': 'REFUSED'}, {'name': 'trailing-json', 'raw_hex': '7b7d7b7d', 'expected': 'REFUSED'}, {'name': 'partial', 'raw_hex': '7b2261223a', 'expected': 'REFUSED'}, {'name': 'depth', 'raw_hex': '5b5b5b5b5b5b5b5b5b5b5b5b5b5b5b5b5b305d5d5d5d5d5d5d5d5d5d5d5d5d5d5d5d5d', 'expected': 'REFUSED'}]}

class PreflightTests(unittest.TestCase):
    def setUp(self):
        self.m = copy.deepcopy(_MANIFEST)
        self.store = dict(_BLOBS)

    def run_api(self):
        return h.preflight(bind(self.m), tuple(self.store.items()))

    def refused(self, result, code=None):
        self.assertEqual(result.result, 'REFUSED')
        self.assertFalse(result.execution_authorized)
        self.assertFalse(result.installed_authority)
        self.assertIsNone(result.runtime_pin)
        self.assertEqual(result.admission, 'REFUSED')
        self.assertEqual(result.readiness, 'REFUSED')
        if code:
            self.assertEqual(result.code, code)

    def replace_blob(self, bid, raw):
        self.store[bid] = raw
        digest = hashlib.sha256(raw).hexdigest()
        for spec in self.m['blob_specs'] + self.m['receipts']:
            if spec.get('blob_id', spec.get('id')) == bid:
                spec.update(bytes=len(raw), sha256=digest)

    def receipt(self, index, mutate):
        bid = self.m['receipts'][index]['blob_id']
        doc = json.loads(self.store[bid])
        mutate(doc)
        self.replace_blob(bid, canonical(doc))

    def test_complete_static_fixture_and_immutable_result(self):
        r = self.run_api()
        self.assertEqual(r.result, 'VALIDATED_STATIC_INPUTS_UNQUALIFIED')
        self.assertEqual(r.admission, 'REFUSED')
        self.assertEqual(r.readiness, 'REFUSED')
        self.assertFalse(r.execution_authorized)
        self.assertFalse(r.installed_authority)
        self.assertIsNone(r.runtime_pin)
        for field in ('receipt_authentication', 'source_binding', 'build_closure',
                      'confinement', 'executable_compatibility'):
            self.assertEqual(getattr(r, field), 'UNVERIFIED')
        with self.assertRaises(AttributeError):
            r.result = 'PASS'

    def test_strict_bool(self):
        self.m['eligibleFINAL'] = 0
        self.refused(self.run_api(), 'CONST')
        self.m = copy.deepcopy(_MANIFEST)
        self.m['schema'] = True
        self.refused(self.run_api(), 'CONST')
        self.m = copy.deepcopy(_MANIFEST)
        self.m['blob_specs'][0]['bytes'] = True
        self.refused(self.run_api(), 'SCHEMA_TYPE')

    def test_digest_rejection(self):
        bid = self.m['inputs'][-1]['blob_id']
        self.store[bid] += b'X'
        self.refused(self.run_api(), 'BLOB_SIZE')
        self.store[bid] = _BLOBS[bid][:-1] + b'X'
        self.refused(self.run_api(), 'BLOB_DIGEST')

    def test_exact_types_and_subclasses_without_callbacks(self):
        class EvilBytes(bytes):
            def __len__(self):
                raise AssertionError('secret')
        class EvilTuple(tuple):
            def __iter__(self):
                raise AssertionError('secret')
        class EvilStr(str):
            def __len__(self):
                raise AssertionError('secret')
        raw = bind(self.m)
        for manifest, blobs in ((EvilBytes(raw), ()), (raw, EvilTuple()),
                                (raw, [()]), (raw, (EvilTuple(),)),
                                (raw, ((EvilStr('b:a'), b''),)),
                                (raw, (('b:a', EvilBytes()),)),
                                (pathlib.Path('/etc/shadow'), ()),
                                (raw, iter(())), (bytearray(raw), ())):
            self.refused(h.preflight(manifest, blobs), 'API_TYPE')

    def test_parser_repertoire_and_grammar(self):
        bad = [b'\xff', b'\xef\xbb\xbf{}', b'{"schema":-0}', b'{"schema":01}',
               b'{"schema":2.0}', b'{"schema":2e0}', b'{"schema":NaN}',
               b'{"schema":Infinity}', b'{"schema":+2}', b'{"schema":2147483648}',
               b'{"schema":22222222222}', b'{"schema":2,"sch\\u0065ma":2}',
               b'{"secret":1}', b'{"policy_id":"\x00"}', b'{"policy_id":"\xc3\xa9"}',
               b'{"policy_id":"\\u00e9"}', b'{"policy_id":"\\ud800"}',
               b'{"policy_id":"\\ud800\\udc00"}', b'{"policy_id":"\\n"}',
               b'{"policy_id":"' + b'A'*4097 + b'"}', b'{} {}', b'[]',
               b'{"schema":2,}', b'{"schema":2}\x0b']
        for raw in bad:
            with self.subTest(raw=raw[:35]):
                self.refused(h.preflight(raw, ()))

    def test_canonical_vectors(self):
        for vector in _VECTORS['positive_primitives']:
            if 'raw_hex' not in vector:
                continue
            # Generic test-only shape; production entry remains manifest-only.
            raw = bytes.fromhex(vector['raw_hex'])
            value = json.loads(raw)
            def shape(v):
                if type(v) is dict:
                    return {'type':'object','properties':{k:shape(x) for k,x in v.items()},
                            'required':list(v)}
                if type(v) is list:
                    return {'type':'array','maxItems':128,'items':shape(v[0]) if v else {}}
                return {'type':{str:'string', int:'integer', type(None):'null'}.get(type(v))}
            budget = h._Budget()
            parsed = h._Parser(raw, budget).parse(shape(value))
            data = h._canonical(parsed, budget)
            self.assertEqual(data.hex(), vector['canonical_hex'])
            self.assertEqual(budget.hash(h._DOMAIN + data), vector['domain_digest'])
        for vector in _VECTORS['negative_primitives']:
            self.refused(h.preflight(bytes.fromhex(vector['raw_hex']), ()))

    def test_unknown_fields_and_caps(self):
        self.m['inputs'][0]['secret'] = 'PAYLOAD_SECRET'
        self.refused(self.run_api(), 'UNKNOWN_FIELD')
        self.refused(h.preflight(b' '*262145, ()), 'API_CAP')
        self.refused(h.preflight(b'{}', tuple(('b:a', b'') for _ in range(257))), 'API_CAP')
        self.refused(h.preflight(b'{}', (('b:a', b'x'*16777217),)), 'API_CAP')
        self.refused(h.preflight(b'{}', (('b:a', b'x'*16777216),
                                        ('b:b', b'x'*16777216), ('b:c', b'x'))), 'API_TOTAL')
        for key, cap in [('inputs',128), ('receipts',64), ('blob_specs',256),
                         ('environments',8), ('supervisors',8), ('namespaces',8),
                         ('prerequisites',256)]:
            self.m = copy.deepcopy(_MANIFEST)
            if self.m[key]:
                member = self.m[key][0]
            else:
                member = {'from_input_id':'i:a', 'to_input_id':'i:b', 'condition_receipt_id':'r:c'}
            self.m[key] = [member]*(cap+1)
            self.refused(self.run_api(), 'ARRAY_CAP')

    def test_parser_preallocation_bounds(self):
        def nested(n):
            schema = {'type':'integer'}
            for _ in range(n):
                schema = {'type':'array','maxItems':1,'items':schema}
            return schema
        self.assertEqual(h._Parser(b'['*16+b'0'+b']'*16, h._Budget()).parse(nested(16)),
                         [[[[[[[[[[[[[[[[0]]]]]]]]]]]]]]]])
        with self.assertRaisesRegex(h._Refusal, 'JSON_DEPTH'):
            h._Parser(b'['*17+b'0'+b']'*17, h._Budget()).parse(nested(17))
        schema = {'type':'object','properties':{str(x):{'type':'integer'} for x in range(65)},'required':[]}
        with self.assertRaisesRegex(h._Refusal, 'JSON_PROPERTIES'):
            h._Parser(canonical({str(x):0 for x in range(65)}), h._Budget()).parse(schema)
        budget = h._Budget()
        budget.nodes = 32768
        with self.assertRaisesRegex(h._Refusal, 'JSON_NODES'):
            h._Parser(b'0', budget).parse({'type':'integer'})
        parser = h._Parser(b'0', h._Budget())
        parser.nodes = 8192
        with self.assertRaisesRegex(h._Refusal, 'JSON_NODES'):
            parser.parse({'type':'integer'})

    def test_manifest_semantic_mutations(self):
        mutations = [
            ('namespace', lambda m: m['namespaces'][0].update(root_input_id='i:missing')),
            ('role', lambda m: m['namespaces'][0].update(home_input_id=m['namespaces'][0]['cwd_input_id'])),
            ('path', lambda m: m['inputs'][0].update(claimed_path='/')),
            ('path-dot', lambda m: m['inputs'][0].update(claimed_path='/../bad')),
            ('duplicate-id', lambda m: m['inputs'].append(dict(m['inputs'][0]))),
            ('typed-ref', lambda m: m['invocation_data'].update(environment_id='i:home')),
            ('env', lambda m: m['environments'][0]['entries'][0].update(value='PAYLOAD_SECRET')),
            ('env-key', lambda m: m['environments'][0]['entries'][0].update(key='PATH')),
            ('env-duplicate', lambda m: m['environments'][0]['entries'].append(dict(m['environments'][0]['entries'][0]))),
            ('argv', lambda m: m['invocation_data'].update(argv=['/etc/shadow'])),
            ('sup-role', lambda m: m['supervisors'][0].update(executable_input_id=m['invocation_data']['executable_input_id'])),
            ('origin', lambda m: m['inputs'][0].update(origin_receipt_id='r:os-kernel')),
            ('required', lambda m: m['required_receipts'].update({'os-kernel':'r:archive-source'})),
        ]
        for name, mutate in mutations:
            with self.subTest(name=name):
                self.m = copy.deepcopy(_MANIFEST)
                mutate(self.m)
                self.refused(self.run_api())

    def test_rebound_receipt_relationships(self):
        for key, value, expected in [('requested_verifier_id','secret-verifier','TRUST_VERIFIER_UNIMPLEMENTED'),
                                     ('architecture','aarch64','RECEIPT_IDENTITY'),
                                     ('payload_sha256','0'*64,'PAYLOAD_BINDING'),
                                     ('requires',['r:archive-source'],'GRAPH_REF')]:
            self.setUp()
            self.receipt(0, lambda d: d.update({key:value}))
            self.refused(self.run_api(), expected)
        self.setUp()
        self.receipt(0, lambda d: d['subjects'][0].update(sha256='0'*64))
        self.refused(self.run_api(), 'SUBJECT_BINDING')
        self.setUp()
        self.receipt(0, lambda d: d['subjects'].append(dict(d['subjects'][0])))
        self.refused(self.run_api(), 'RECEIPT_SUBJECT')
        self.setUp()
        self.receipt(0, lambda d: d.update(payload_blob_id='b:missing'))
        self.refused(self.run_api())

    def rebind_subjects(self):
        specs = {x['id']:x for x in self.m['blob_specs']}
        inputs = {x['id']:x for x in self.m['inputs']}
        for idx in range(len(self.m['receipts'])):
            def mutate(doc):
                for subject in doc['subjects']:
                    inp = inputs[subject['input_id']]
                    spec = specs[inp['blob_id']]
                    subject.update(sha256=spec['sha256'], bytes=spec['bytes'], architecture=inp['architecture'])
            self.receipt(idx, mutate)

    def test_rebound_role_and_forest(self):
        self.m['inputs'][-1]['architecture'] = 'data'
        self.rebind_subjects()
        self.refused(self.run_api(), 'ROLE_ARCHITECTURE')
        self.setUp()
        directory = next(i for i in self.m['inputs'] if i['role']=='namespace-root')
        doc = json.loads(self.store[directory['blob_id']])
        doc['children'].append(dict(doc['children'][0]))
        self.replace_blob(directory['blob_id'], canonical(doc))
        self.rebind_subjects()
        self.refused(self.run_api(), 'CHILD_NAME')
        self.setUp()
        directory = next(i for i in self.m['inputs'] if i['role']=='namespace-root')
        doc = json.loads(self.store[directory['blob_id']])
        doc['children'].pop()
        self.replace_blob(directory['blob_id'], canonical(doc))
        self.rebind_subjects()
        self.refused(self.run_api(), 'FOREST_REACHABILITY')

    def test_coherently_renamed_root_is_not_confinement(self):
        old = self.m['inputs'][0]['claimed_path']
        for item in self.m['inputs']:
            item['claimed_path'] = '/untrusted-secret-root' + item['claimed_path'][len(old):]
        for env in self.m['environments']:
            for entry in env['entries']:
                if entry['key'] in ('HOME','TMPDIR'):
                    entry['value'] = '/untrusted-secret-root' + entry['value'][len(old):]
        inv = self.m['invocation_data']
        inv['argv'][0] = '/untrusted-secret-root' + inv['argv'][0][len(old):]
        r = self.run_api()
        self.assertEqual(r.result, 'VALIDATED_STATIC_INPUTS_UNQUALIFIED')
        self.assertEqual(r.confinement, 'UNVERIFIED')

    def test_dag_shared_subgraphs_depth_and_cycles(self):
        nodes = list(range(30))
        edges = [(a,b) for a in range(0,26,2) for b in (a+2,a+3)]
        edges += [(a,b) for a in range(1,26,2) for b in (a+1,a+2)]
        h._dag(nodes, edges, h._Budget())
        h._dag(list(range(16)), [(x,x+1) for x in range(15)], h._Budget())
        for nodes, edges in [(list(range(17)),[(x,x+1) for x in range(16)]),
                             ([0,1],[(0,1),(1,0)]), ([0],[(0,0)]),
                             ([0,1],[(0,1),(0,1)]), ([0],[(0,1)])]:
            with self.assertRaises(h._Refusal):
                h._dag(nodes, edges, h._Budget())

    def test_deadline_clock_hash_failures_and_redaction(self):
        raw, blobs = bind(self.m), tuple(self.store.items())
        with patch.object(h.time, 'monotonic', side_effect=[0,3]):
            self.refused(h.preflight(raw, blobs), 'DEADLINE')
        with patch.object(h.time, 'monotonic', side_effect=RuntimeError('PAYLOAD_SECRET')):
            result = h.preflight(raw, blobs)
            self.refused(result, 'INTERNAL_REFUSAL')
            self.assertNotIn('PAYLOAD_SECRET', repr(result))
        with patch.object(h.hashlib, 'sha256', side_effect=RuntimeError('PAYLOAD_SECRET')):
            result = h.preflight(raw, blobs)
            self.refused(result, 'INTERNAL_REFUSAL')
            self.assertNotIn('PAYLOAD_SECRET', repr(result))
        self.m['input_set_id'] = '0'*64
        with patch.object(h._Budget, 'hash', return_value='1'*64) as hashing:
            self.refused(h.preflight(canonical(self.m), blobs), 'INPUT_SET_ID')
            self.assertEqual(hashing.call_count,1)
        with patch.object(h.time,'monotonic',return_value=0):
            budget = h._Budget()
            with patch.object(budget, 'check', side_effect=[None,None,None,h._Refusal('DEADLINE')]) as checks:
                with self.assertRaises(h._Refusal):
                    budget.hash(b'x'*200000)
                self.assertEqual(checks.call_count,4)

    def add_receipt(self, rid, requires=(), padding=0):
        doc = json.loads(self.store[self.m['receipts'][0]['blob_id']])
        doc.update(id=rid, kind='condition', requires=list(requires))
        raw = canonical(doc)
        raw += b' ' * max(0, padding-len(raw))
        bid = 'b:' + rid[2:]
        self.store[bid] = raw
        spec = {'id':bid, 'bytes':len(raw), 'sha256':hashlib.sha256(raw).hexdigest()}
        self.m['blob_specs'].append(spec)
        self.m['receipts'].append(dict(spec, id=rid, kind='condition', blob_id=bid))
        return rid

    def test_api_receipt_and_prerequisite_graphs(self):
        condition = self.add_receipt('r:condition')
        self.m['prerequisites'] = [
            {'from_input_id':a, 'to_input_id':b, 'condition_receipt_id':condition}
            for a,b in [('i:app','i:cwd'),('i:app','i:home'),
                        ('i:cwd','i:temp'),('i:home','i:temp')]]
        self.assertEqual(self.run_api().result,'VALIDATED_STATIC_INPUTS_UNQUALIFIED')
        self.m['prerequisites'].append(dict(self.m['prerequisites'][0]))
        self.refused(self.run_api(), 'GRAPH_EDGES')
        self.m['prerequisites'].pop()
        self.m['prerequisites'].append({'from_input_id':'i:temp', 'to_input_id':'i:app',
                                        'condition_receipt_id':condition})
        self.refused(self.run_api(), 'GRAPH_DEPTH_CYCLE')
        self.setUp()
        self.add_receipt('r:condition')
        self.receipt(len(self.m['receipts'])-1, lambda d: d.update(subjects=[d['subjects'][0]]))
        self.m['prerequisites'] = [{'from_input_id':'i:app','to_input_id':'i:home',
                                    'condition_receipt_id':'r:condition'}]
        self.refused(self.run_api(), 'POLICY_SUBJECT')
        self.setUp()
        for x in range(16):
            self.add_receipt('r:chain'+str(x), ['r:chain'+str(x+1)] if x<15 else [])
        self.assertEqual(self.run_api().result,'VALIDATED_STATIC_INPUTS_UNQUALIFIED')
        self.add_receipt('r:chain16',['r:chain0'])
        self.refused(self.run_api(), 'GRAPH_DEPTH_CYCLE')

    def test_receipt_aggregate_and_payload_caps(self):
        for x in range(33):
            self.add_receipt('r:padded'+str(x),padding=32768)
        self.refused(self.run_api(),'RECEIPT_TOTAL')
        self.setUp()
        self.receipt(0,lambda d:d.update(payload_bytes=65537))
        self.refused(self.run_api(),'INTEGER')
        self.setUp()
        self.receipt(0,lambda d:d.update(payload_bytes=0))
        self.refused(self.run_api(),'INTEGER')
        self.setUp()
        self.m['receipts'][0]['bytes']=32769
        self.refused(self.run_api(),'INTEGER')

    def test_directory_document_and_aggregate_caps(self):
        for count,size in ((1,16385),(33,16384)):
            self.setUp()
            raw = canonical({'schema':2,'children':[]})
            raw += b' '*(size-len(raw))
            bid = 'b:padded-directory'
            self.store[bid] = raw
            spec = {'id':bid,'bytes':len(raw),'sha256':hashlib.sha256(raw).hexdigest()}
            self.m['blob_specs'].append(spec)
            new_subjects = []
            for x in range(count):
                iid = 'i:directory'+str(x)
                self.m['inputs'].append({'id':iid,'blob_id':bid,'claimed_path':'/untrusted/dir'+str(x),
                    'role':'directory','kind':'directory-manifest','architecture':'data',
                    'origin_receipt_id':'r:archive-source'})
                new_subjects.append({'input_id':iid,'sha256':spec['sha256'],
                                     'bytes':len(raw),'architecture':'data'})
            self.receipt(0,lambda d:d['subjects'].extend(new_subjects))
            self.refused(self.run_api(),'DIRECTORY_BYTES')

    def test_receipt_edge_aggregate_cap(self):
        required = [r['id'] for r in self.m['receipts']]
        for x in range(29):
            self.add_receipt('r:edges'+str(x),required)
        self.refused(self.run_api(),'GRAPH_EDGES')

    def test_policy_binding_and_store_coverage(self):
        self.assertEqual(hashlib.sha256(canonical(h._POLICY)).hexdigest(),h.POLICY_SHA256)
        bid = self.m['blob_specs'][0]['id']
        del self.store[bid]
        self.refused(self.run_api(),'STORE_COVERAGE')
        self.setUp()
        self.store['b:extra']=b''
        self.refused(self.run_api(),'STORE_COVERAGE')
        self.setUp()
        raw=bind(self.m)
        self.refused(h.preflight(raw,tuple(self.store.items())+(next(iter(self.store.items())),)),
                     'DUPLICATE_BLOB')
        with patch.object(h.time,'monotonic',side_effect=h._Refusal('PAYLOAD_SECRET')):
            self.refused(h.preflight(raw,tuple(self.store.items())),'INTERNAL_REFUSAL')

    def test_zero_io_and_no_target_open(self):
        raw, blobs = bind(self.m), tuple(self.store.items())
        calls = []
        def forbidden(*args, **kwargs):
            calls.append('IO')
            raise AssertionError('PAYLOAD_SECRET')
        targets = [(builtins,'open'),(io,'open'),(os,'open'),(os,'stat'),
                   (os,'getenv'),(os,'system'),(socket,'socket'),
                   (subprocess,'Popen'),(builtins,'print'),(builtins,'__import__')]
        patches = [patch.object(obj,name,forbidden) for obj,name in targets]
        for p in patches:
            p.start()
        try:
            good = h.preflight(raw,blobs)
            bad = h.preflight(b'{"secret":"PAYLOAD_SECRET"}',blobs)
        finally:
            for p in reversed(patches):
                p.stop()
        self.assertEqual(calls,[])
        self.assertEqual(good.result,'VALIDATED_STATIC_INPUTS_UNQUALIFIED')
        self.refused(bad)
        self.assertNotIn('PAYLOAD_SECRET',repr(bad))

    def test_bounded_random_malformed_bytes_never_escape(self):
        rng = random.Random(14)
        for _ in range(250):
            raw = bytes(rng.randrange(256) for _ in range(rng.randrange(100)))
            self.refused(h.preflight(raw, ()))


if __name__ == '__main__':
    unittest.main()
