"""Compiles note.vert and note.frag into ../note_spv.h. Needs glslc of the Vulkan SDK, only after a change."""
import os
import struct
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
out = ['#pragma once', '', '// Made by shaders/build_shaders.py from note.vert and note.frag. Do not edit.', '',
       '#include <cstdint>', '', 'namespace EslNote', '{']
for name, constant in ('note.vert', 'kNoteVertSpv'), ('note.frag', 'kNoteFragSpv'):
    code = subprocess.run(['glslc', '--target-env=vulkan1.0', '-O', os.path.join(HERE, name), '-o', '-'],
                          check=True, stdout=subprocess.PIPE).stdout
    words = ['0x%08X' % word for word in struct.unpack('<%dI' % (len(code) // 4), code)]
    out.append('    const std::uint32_t %s[] = {' % constant)
    out += ['        ' + ', '.join(words[i:i + 12]) + ',' for i in range(0, len(words), 12)]
    out.append('    };')
out += ['}', '']
with open(os.path.join(HERE, '..', 'note_spv.h'), 'w', newline='\n') as file:
    file.write('\n'.join(out))
