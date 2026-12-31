STRING b'KeyboardLightModeGetting' 0xc8a05
refs: []
STRING b'KeyboardLightGetting' 0xc86b0
refs: ['0x18007e445']
18007e325: and al, 0x60
18007e327: cmp byte ptr [rdi + 0x19], 0
18007e32b: jne 0x18007e37c
18007e32d: cmp qword ptr [rdi + 0x38], 7
18007e332: lea rax, [rdi + 0x20]
18007e336: jbe 0x18007e33c
18007e338: mov rax, qword ptr [rdi + 0x20]
18007e33c: cmp qword ptr [rbx + 0x18], 7
18007e341: mov r9, rbx
18007e344: jbe 0x18007e349
18007e346: mov r9, qword ptr [rbx]
18007e349: mov r10, qword ptr [rdi + 0x30]
18007e34d: mov r11, qword ptr [rbx + 0x10]
18007e351: cmp r10, r11
18007e354: mov rcx, r11
18007e357: cmovb rcx, r10
18007e35b: test rcx, rcx
18007e35e: je 0x18007e377
18007e360: sub r9, rax
18007e363: movzx edx, word ptr [r9 + rax]
18007e368: cmp dx, word ptr [rax]
18007e36b: jne 0x18007e3b1
18007e36d: add rax, 2
18007e371: sub rcx, 1
18007e375: jne 0x18007e363
18007e377: cmp r11, r10
18007e37a: jae 0x18007e37f
18007e37c: mov rdi, r14
18007e37f: cmp rdi, r14
18007e382: mov r14, qword ptr [rsp + 0x28]
18007e387: je 0x18007e39f
18007e389: cmp dword ptr [rdi + 0x40], r12d
18007e38d: jne 0x18007e39f
18007e38f: lea rdx, [rip + 0x49fda]
18007e396: mov rcx, r15
18007e399: call qword ptr [rip + 0x36171]
18007e39f: mov rdi, qword ptr [rsp + 0x30]
18007e3a4: mov r15, qword ptr [rsp + 0x20]
18007e3a9: add rsp, 0x38
18007e3ad: pop r12
18007e3af: pop rbx
18007e3b0: ret 
18007e3b1: jb 0x18007e37c
18007e3b3: jmp 0x18007e37f
18007e3b5: int3 
18007e3b6: int3 
18007e3b7: int3 
18007e3b8: int3 
18007e3b9: int3 
18007e3ba: int3 
18007e3bb: int3 
18007e3bc: int3 
18007e3bd: int3 
18007e3be: int3 
18007e3bf: int3 
18007e3c0: mov qword ptr [rsp + 0x18], rbx
18007e3c5: mov qword ptr [rsp + 0x20], rsi
18007e3ca: push rdi
18007e3cb: push r12
18007e3cd: push r13
18007e3cf: push r14
18007e3d1: push r15
18007e3d3: sub rsp, 0x220
18007e3da: mov rax, qword ptr [rip + 0x6e35f]
18007e3e1: xor rax, rsp
18007e3e4: mov qword ptr [rsp + 0x210], rax
18007e3ec: movzx ebx, dx
18007e3ef: mov r14, rcx
18007e3f2: mov word ptr [rsp + 0x30], dx
18007e3f7: movzx r12d, dx
18007e3fb: mov qword ptr [rsp + 0x40], rcx
18007e400: movzx r15d, dx
18007e404: xor esi, esi
18007e406: call qword ptr [rip + 0x3704c]
18007e40c: mov rdx, rax
18007e40f: lea rcx, [rsp + 0x130]
18007e417: call qword ptr [rip + 0x37033]
18007e41d: nop 
18007e41e: mov edx, 0x7530
18007e423: lea rcx, [rsp + 0x130]
18007e42b: call qword ptr [rip + 0x37017]
18007e431: test al, al
18007e433: je 0x18007e513
18007e439: call qword ptr [rip + 0x37001]
18007e43f: mov rdi, rax
18007e442: lea rdx, [rip + 0x4b267]
18007e449: mov rcx, rax
18007e44c: call 0x18001b370
18007e451: movzx edx, bx
18007e454: mov rcx, rax
18007e457: call qword ptr [rip + 0x366d3]
18007e45d: lea rdx, [rip + 0x3d0bc]
18007e464: mov rcx, rax
18007e467: call 0x18001b370
18007e46c: lea rdx, [rip + 0x4b265]
18007e473: mov rcx, rax
18007e476: call 0x18001b370
18007e47b: lea rdx, [rip + 0x3d09a]
18007e482: mov rcx, rax
18007e485: call 0x18001b370
18007e48a: lea rcx, [rdi + 8]
18007e48e: lea rdx, [rsp + 0x50]
18007e493: call 0x180019c50
18007e498: nop 
18007e499: lea rax, [rip + 0x4b2c0]
18007e4a0: mov qword ptr [rsp + 0x28], rax
18007e4a5: mov dword ptr [rsp + 0x20], 0x41a
18007e4ad: lea r9, [rip + 0x4a5dc]
18007e4b4: lea r8, [rsp + 0x50]
18007e4b9: mov edx, 0x7530
18007e4be: lea rcx, [rsp + 0x130]
18007e4c6: call qword ptr [rip + 0x36f94]
18007e4cc: nop 
18007e4cd: mov rdx, qword ptr [rsp + 0x68]
18007e4d2: cmp rdx, 7
18007e4d6: jbe 0x18007e513
18007e4d8: lea rdx, [rdx*2 + 2]
18007e4e0: mov rcx, qword ptr [rsp + 0x50]
18007e4e5: mov rax, rcx
18007e4e8: cmp rdx, 0x1000
18007e4ef: jb 0x18007e50d
18007e4f1: add rdx, 0x27
18007e4f5: mov rcx, qword ptr [rcx - 8]
18007e4f9: sub rax, rcx
18007e4fc: add rax, -8
18007e500: cmp rax, 0x1f
18007e504: jbe 0x18007e50d
18007e506: call qword ptr [rip + 0x36dec]
18007e50c: int3 
18007e50d: call 0x1800887ac
18007e512: nop 
18007e513: lea rcx, [rsp + 0x130]
18007e51b: call qword ptr [rip + 0x36f47]
18007e521: nop 
18007e522: jmp 0x18007e538
18007e524: xor esi, esi
18007e526: movzx ebx, word ptr [rsp + 0x30]
18007e52b: movzx r12d, bx
18007e52f: mov r14, qword ptr [rsp + 0x40]
18007e534: movzx r15d, bx
18007e538: lea rdx, [rip + 0x3c971]
18007e53f: mov rcx, qword ptr [r14 + 0x18]
18007e543: call qword ptr [rip + 0x35d27]
18007e549: mov rdi, rax
18007e54c: lea rdx, [rip + 0x3ccbd]
18007e553: mov rcx, qword ptr [r14 + 0x18]
18007e557: call qword ptr [rip + 0x35d13]
18007e55d: mov r13, rax
18007e560: lea rdx, [rip + 0x3ccc9]
18007e567: mov rcx, qword ptr [r14 + 0x18]
18007e56b: call qword ptr [rip + 0x35cff]
18007e571: mov qword ptr [rsp + 0x40], rax
18007e576: test rdi, rdi
18007e579: je 0x18007e97b
18007e57f: test r13, r13
18007e582: je 0x18007e97b
18007e588: test rax, rax
18007e58b: je 0x18007e97b
18007e591: call 0x180079ac0
18007e596: test al, al
18007e598: jne 0x18007e97b
18007e59e: mov rax, qword ptr [r13]
18007e5a2: mov dl, 1
18007e5a4: mov rcx, r13
18007e5a7: call qword ptr [rax + 0x220]
18007e5ad: mov rcx, qword ptr [rsp + 0x40]
18007e5b2: mov rax, qword ptr [rcx]
18007e5b5: movzx edx, byte ptr [r14 + 0x48]
18007e5ba: call qword ptr [rax + 0x220]
18007e5c0: mov word ptr [r14 + 0x60], r15w
18007e5c5: call qword ptr [rip + 0x35e8d]
18007e5cb: mov r14, rax
18007e5ce: xorps xmm0, xmm0
18007e5d1: movups xmmword ptr [rsp + 0x50], xmm0
18007e5d6: xorps xmm1, xmm1
18007e5d9: movdqu xmmword ptr [rsp + 0x60], xmm1
18007e5df: xor r8d, r8d
18007e5e2: lea rdx, [rip + 0x3c608]
18007e5e9: lea rcx, [rsp + 0x50]
18007e5ee: call 0x180015a50
18007e5f3: nop 
18007e5f4: xorps xmm0, xmm0
18007e5f7: movups xmmword ptr [rsp + 0x78], xmm0
18007e5fc: xorps xmm1, xmm1
18007e5ff: movdqu xmmword ptr [rsp + 0x88], xmm1
18007e608: mov r8d, 9
18007e60e: lea rdx, [rip + 0x45fab]
18007e615: lea rcx, [rsp + 0x78]
18007e61a: call 0x180015a50
18007e61f: nop 
========================================
