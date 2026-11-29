"""Read one existing dump with installed Windows dbgeng.dll; no live attachment.

API indices/structures checked against Microsoft's DbgEng.h retained in the
native-verifier-triage evidence. Symbols are local only; no live attachment.
"""
import ctypes as c
import hashlib
import json
import os
from pathlib import Path
import sys
import struct
import uuid

os.environ['_NT_SYMBOL_PATH'] = ''
os.environ['_NT_ALT_SYMBOL_PATH'] = ''
U32, U64, PTR = c.c_ulong, c.c_ulonglong, c.c_void_p
GUID = c.c_ubyte * 16

class Frame(c.Structure):
    _fields_ = [('InstructionOffset', U64), ('ReturnOffset', U64),
                ('FrameOffset', U64), ('StackOffset', U64), ('FuncTableEntry', U64),
                ('Params', U64 * 4), ('Reserved', U64 * 6),
                ('Virtual', c.c_int), ('FrameNumber', U32)]

def guid(text):
    return GUID.from_buffer_copy(uuid.UUID(text).bytes_le)

def method(obj, index, *argtypes):
    table = c.cast(obj, c.POINTER(c.POINTER(PTR))).contents
    return c.WINFUNCTYPE(c.c_long, PTR, *argtypes)(table[index])

def checked(result, name):
    if result < 0:
        raise OSError(f'{name}: HRESULT 0x{result & 0xffffffff:08X}')

def query(client, iid):
    result = PTR()
    checked(method(client, 0, c.POINTER(GUID), c.POINTER(PTR))(client, c.byref(guid(iid)), c.byref(result)), 'QueryInterface')
    return result

dump = Path(sys.argv[1]).resolve(strict=True)
destination = Path(sys.argv[2])
with dump.open('rb') as stream:
    signature, version, streams, directory = struct.unpack('<4I', stream.read(16))
    if signature != 0x504D444D:
        raise ValueError('Expected a Windows minidump')
    stream.seek(directory)
    has_exception = any(struct.unpack('<3I', stream.read(12))[0] == 6 for _ in range(streams))
engine = c.WinDLL(str(Path(os.environ['WINDIR']) / 'System32' / 'dbgeng.dll'))
engine.DebugCreate.argtypes = [c.POINTER(GUID), c.POINTER(PTR)]
engine.DebugCreate.restype = c.c_long
client = PTR()
checked(engine.DebugCreate(c.byref(guid('27fe5639-8407-4f47-8364-ee118fb08ac8')), c.byref(client)), 'DebugCreate')
control = symbols = system = None
try:
    control = query(client, '5182e668-105e-416e-ad92-24ef800424ba')
    symbols = query(client, '8c31e98c-983a-48a5-9016-6fe5d667a950')
    system = query(client, '6b86fe2c-2c4f-4f0c-9da2-174311acc327')
    checked(method(symbols, 41, c.c_char_p)(symbols, b''), 'SetSymbolPath')
    checked(method(client, 19, c.c_char_p)(client, str(dump).encode('mbcs')), 'OpenDumpFile')
    checked(method(control, 93, U32, U32)(control, 0, 30000), 'WaitForEvent')
    if has_exception:
        checked(method(control, 66, U32, c.c_char_p, U32)(control, 3, b'.ecxr', 6), '.ecxr')
    def stack():
        frames = (Frame * 64)()
        count = U32()
        checked(method(control, 31, U64, U64, U64, c.POINTER(Frame), U32, c.POINTER(U32))(
            control, 0, 0, 0, frames, len(frames), c.byref(count)), 'GetStackTrace')
        resolved = []
        for frame in frames[:count.value]:
            name = c.create_string_buffer(4096)
            size, displacement = U32(), U64()
            status = method(symbols, 7, U64, PTR, U32, c.POINTER(U32), c.POINTER(U64))(
                symbols, frame.InstructionOffset, name, len(name), c.byref(size), c.byref(displacement))
            resolved.append(dict(number=frame.FrameNumber, instruction=f'0x{frame.InstructionOffset:016X}',
                                 stack=f'0x{frame.StackOffset:016X}',
                                 nearestExport=name.value.decode('mbcs', errors='replace') if status >= 0 else None,
                                 displacement=f'0x{displacement.value:X}' if status >= 0 else None))
        return resolved
    resolved = stack()
    thread_count = U32()
    checked(method(system, 9, c.POINTER(U32))(system, c.byref(thread_count)), 'GetNumberThreads')
    ids, os_ids = (U32 * thread_count.value)(), (U32 * thread_count.value)()
    checked(method(system, 11, U32, U32, c.POINTER(U32), c.POINTER(U32))(
        system, 0, thread_count.value, ids, os_ids), 'GetThreadIdsByIndex')
    threads = []
    for thread_id, os_id in zip(ids, os_ids):
        checked(method(system, 6, U32)(system, thread_id), 'SetCurrentThreadId')
        try:
            frames = stack()
            threads.append(dict(debugId=thread_id, osId=os_id, frames=frames))
        except OSError as error:
            threads.append(dict(debugId=thread_id, osId=os_id, error=str(error)))
    result = dict(dump=str(dump), dumpSha256=hashlib.sha256(dump.read_bytes()).hexdigest(),
                  symbolSource='Local module exports only; nearest export is not an exact private function name',
                  hasException=has_exception,
                  initialStackKind='exception context' if has_exception else 'initial selected thread; not a fault',
                  initialStack=resolved, threads=threads)
    destination.write_text(json.dumps(result, indent=2), encoding='utf-8')
    print(json.dumps(dict(hasException=has_exception, threadCount=len(threads),
                          mediaThreads=[t for t in threads if any(
                              any(m in (f['nearestExport'] or '').lower() for m in ['nven', 'nvh264', 'mfplat', 'mfreadwrite'])
                              for f in t.get('frames', []))]), indent=2))
finally:
    method(client, 26, U32)(client, 0)  # EndSession(DEBUG_END_PASSIVE)
    for interface in (system, symbols, control, client):
        if interface:
            method(interface, 2)(interface)
