18007b000: stc 
18007b002: dec dword ptr [rax - 0x73]
18007b005: and al, 0x50
18007b008: call 0x18000aa20
18007b00d: mov rbx, qword ptr [r13]
18007b011: movabs rax, 0x492492492492492
18007b01b: cmp qword ptr [r13 + 8], rax
18007b01f: je 0x18007b123
18007b025: mov qword ptr [rsp + 0xa0], r13
18007b02d: mov qword ptr [rsp + 0xa8], r12
18007b035: mov ecx, 0x38
18007b03a: call 0x180092940
18007b03f: mov rdi, rax
18007b042: mov qword ptr [rsp + 0xa8], rax
18007b04a: mov ecx, dword ptr [rsp + 0x138]
18007b051: mov dword ptr [rax + 0x10], ecx
18007b054: lea rcx, [rax + 0x18]
18007b058: lea rdx, [rsp + 0x140]
18007b060: call 0x18000fb80
18007b065: nop 
18007b066: inc qword ptr [r13 + 8]
18007b06a: mov rcx, qword ptr [rbx + 8]
18007b06e: mov qword ptr [rdi], rbx
18007b071: mov qword ptr [rdi + 8], rcx
18007b075: mov qword ptr [rsp + 0xa8], r12
18007b07d: mov qword ptr [rbx + 8], rdi
18007b081: mov qword ptr [rcx], rdi
18007b084: lea rcx, [rsp + 0x140]
18007b08c: call 0x18000aa20
18007b091: mov rsi, qword ptr [rsp + 0x78]
18007b096: mov r14d, dword ptr [rsp + 0x70]
18007b09b: mov r15d, dword ptr [rsp + 0x40]
18007b0a0: lea rcx, [rsp + 0xb8]
18007b0a8: call 0x18000aa20
18007b0ad: inc r15d
18007b0b0: mov dword ptr [rsp + 0x40], r15d
18007b0b5: lea r8, [rsp + 0x160]
18007b0bd: mov edx, r15d
18007b0c0: mov rcx, rsi
18007b0c3: call qword ptr [rip + 0x2a75f]
18007b0c9: test eax, eax
18007b0cb: jne 0x18007a820
18007b0d1: mov rcx, rsi
18007b0d4: call qword ptr [rip + 0x2a746]
18007b0da: nop 
18007b0db: lea rcx, [rsp + 0xd8]
18007b0e3: call 0x18000aa20
18007b0e8: mov rcx, qword ptr [rsp + 0x1a8]
18007b0f0: xor rcx, rsp
18007b0f3: call 0x180092800
18007b0f8: lea r11, [rsp + 0x1b0]
18007b100: mov rbx, qword ptr [r11 + 0x30]
18007b104: mov rsi, qword ptr [r11 + 0x38]
18007b108: mov rsp, r11
18007b10b: pop r15
18007b10d: pop r14
18007b10f: pop r13
18007b111: pop r12
18007b113: pop rdi
18007b114: ret 
18007b115: lea rcx, [rip + 0x3439c]
18007b11c: call qword ptr [rip + 0x2a556]
18007b122: nop 
18007b123: lea rcx, [rip + 0x3438e]
18007b12a: call qword ptr [rip + 0x2a548]
18007b130: int3 
18007b131: call 0x1800082b0
18007b136: nop 
18007b137: call 0x1800082b0
18007b13c: nop 
18007b13d: call 0x18000bd40
18007b142: int3 
18007b143: int3 
18007b144: int3 
18007b145: int3 
18007b146: int3 
18007b147: int3 
18007b148: int3 
18007b149: int3 
18007b14a: int3 
18007b14b: int3 
18007b14c: int3 
18007b14d: int3 
18007b14e: int3 
18007b14f: int3 
18007b150: mov qword ptr [rsp + 8], rbx
18007b155: push rsi
18007b156: push rdi
18007b157: push r14
18007b159: sub rsp, 0x230
18007b160: mov rax, qword ptr [rip + 0x565d9]
18007b167: xor rax, rsp
18007b16a: mov qword ptr [rsp + 0x220], rax
18007b172: mov rbx, r8
18007b175: mov rsi, rdx
18007b178: xor r14d, r14d
18007b17b: mov dword ptr [rsp + 0x34], r14d
18007b180: xor dil, dil
18007b183: mov byte ptr [rsp + 0x30], dil
18007b188: xorps xmm0, xmm0
18007b18b: movups xmmword ptr [rsp + 0xe0], xmm0
18007b193: movups xmmword ptr [rsp + 0xf0], xmm0
18007b19b: movups xmmword ptr [rsp + 0x100], xmm0
18007b1a3: movups xmmword ptr [rsp + 0x110], xmm0
18007b1ab: xor edx, edx
18007b1ad: mov r8d, 0x100
18007b1b3: lea rcx, [rsp + 0x120]
18007b1bb: call 0x1800938e0
18007b1c0: xorps xmm0, xmm0
18007b1c3: movups xmmword ptr [rsp + 0x40], xmm0
18007b1c8: mov qword ptr [rsp + 0x50], r14
18007b1cd: mov qword ptr [rsp + 0x58], r14
18007b1d2: lea r8d, [r14 + 8]
18007b1d6: lea rdx, [rip + 0x2cea3]
18007b1dd: lea rcx, [rsp + 0x40]
18007b1e2: call 0x18000b150
18007b1e7: lea rdx, [rsp + 0x40]
18007b1ec: lea rcx, [rsp + 0x90]
18007b1f4: call qword ptr [rip + 0x2a95e]
18007b1fa: nop 
18007b1fb: mov word ptr [rsp + 0xe0], 0x1306
18007b205: mov dword ptr [rsp + 0x20], 0x100
18007b20d: lea r9, [rsp + 0x120]
18007b215: lea r8d, [r14 + 0x40]
18007b219: lea rdx, [rsp + 0xe0]
18007b221: lea rcx, [rsp + 0x90]
18007b229: call qword ptr [rip + 0x2a721]
18007b22f: test al, al
18007b231: je 0x18007b3e5
18007b237: cmp byte ptr [rsp + 0x120], dil
18007b23f: jne 0x18007b26b
18007b241: mov dil, 1
18007b244: movzx eax, byte ptr [rsp + 0x121]
18007b24c: mov byte ptr [rsi], al
18007b24e: cmp al, 2
18007b250: je 0x18007b3e5
18007b256: cmp al, 0xff
18007b258: je 0x18007b3e5
18007b25e: mov rdx, rbx
18007b261: call 0x18007b420
18007b266: jmp 0x18007b3e5
18007b26b: call qword ptr [rip + 0x2ac7f]
18007b271: mov rdx, rax
18007b274: lea rcx, [rsp + 0x80]
18007b27c: call qword ptr [rip + 0x2ac4e]
18007b282: nop 
18007b283: mov edx, 0x9c40
18007b288: lea rcx, [rsp + 0x80]
18007b290: call qword ptr [rip + 0x2ac42]
18007b296: test al, al
18007b298: je 0x18007b3cf
18007b29e: call qword ptr [rip + 0x2ac3c]
18007b2a4: mov rbx, rax
18007b2a7: lea rdx, [rip + 0x34da2]
18007b2ae: mov rcx, rax
18007b2b1: call 0x18000ac90
18007b2b6: lea rdx, [rip + 0x2cbab]
18007b2bd: mov rcx, rax
18007b2c0: call 0x18000ac90
18007b2c5: lea rdx, [rip + 0x34ebc]
18007b2cc: mov rcx, rax
18007b2cf: call 0x18000ac90
18007b2d4: lea rdx, [rip + 0x2cb5d]
18007b2db: mov rcx, rax
18007b2de: call 0x18000ac90
18007b2e3: nop 
18007b2e4: xorps xmm0, xmm0
18007b2e7: movups xmmword ptr [rsp + 0x60], xmm0
18007b2ec: movdqa xmm1, xmmword ptr [rip + 0x36a4c]
18007b2f4: movdqu xmmword ptr [rsp + 0x70], xmm1
18007b2fa: mov word ptr [rsp + 0x60], r14w
18007b300: mov dword ptr [rsp + 0x34], 2
18007b308: movups xmmword ptr [rsp + 0x40], xmm0
18007b30d: mov ecx, dword ptr [rbx + 0x78]
18007b310: mov eax, ecx
18007b312: and al, 0x22
18007b314: cmp al, 2
18007b316: je 0x18007b34b
18007b318: mov rax, qword ptr [rbx + 0x48]
18007b31c: mov r8, qword ptr [rax]
18007b31f: test r8, r8
18007b322: je 0x18007b34b
18007b324: mov rax, qword ptr [rbx + 0x28]
18007b328: mov rdx, qword ptr [rax]
18007b32b: mov qword ptr [rsp + 0x38], r8
18007b330: lea rax, [rbx + 0x70]
18007b334: lea rcx, [rsp + 0x38]
18007b339: cmp r8, qword ptr [rax]
18007b33c: cmovb rcx, rax
18007b340: mov r8, qword ptr [rcx]
18007b343: sub r8, rdx
18007b346: sar r8, 1
18007b349: jmp 0x18007b380
18007b34b: test cl, 4
18007b34e: jne 0x18007b376
18007b350: mov rax, qword ptr [rbx + 0x40]
18007b354: mov r8, qword ptr [rax]
18007b357: test r8, r8
18007b35a: je 0x18007b376
18007b35c: mov rax, qword ptr [rbx + 0x20]
18007b360: mov rdx, qword ptr [rax]
18007b363: mov rax, qword ptr [rbx + 0x58]
18007b367: movsxd rcx, dword ptr [rax]
18007b36a: lea r8, [r8 + rcx*2]
18007b36e: sub r8, rdx
18007b371: sar r8, 1
18007b374: jmp 0x18007b380
18007b376: mov r8, qword ptr [rsp + 0x48]
18007b37b: mov rdx, qword ptr [rsp + 0x40]
18007b380: test rdx, rdx
18007b383: je 0x18007b390
18007b385: lea rcx, [rsp + 0x60]
18007b38a: call 0x18000a2c0
18007b38f: nop 
18007b390: lea rax, [rip + 0x34ce9]
18007b397: mov qword ptr [rsp + 0x28], rax
18007b39c: mov dword ptr [rsp + 0x20], 0xac
18007b3a4: lea r9, [rip + 0x34b65]
18007b3ab: lea r8, [rsp + 0x60]
18007b3b0: mov edx, 0x9c40
18007b3b5: lea rcx, [rsp + 0x80]
18007b3bd: call qword ptr [rip + 0x2ab25]
18007b3c3: nop 
18007b3c4: lea rcx, [rsp + 0x60]
18007b3c9: call 0x18000aa20
18007b3ce: nop 
18007b3cf: lea rcx, [rsp + 0x80]
18007b3d7: call qword ptr [rip + 0x2aaeb]
18007b3dd: nop 
18007b3de: jmp 0x18007b3e5
18007b3e0: movzx edi, byte ptr [rsp + 0x30]
18007b3e5: lea rcx, [rsp + 0x90]
18007b3ed: call qword ptr [rip + 0x2a76d]
18007b3f3: movzx eax, dil
18007b3f7: mov rcx, qword ptr [rsp + 0x220]
18007b3ff: xor rcx, rsp
18007b402: call 0x180092800
18007b407: mov rbx, qword ptr [rsp + 0x250]
18007b40f: add rsp, 0x230
18007b416: pop r14
18007b418: pop rdi
18007b419: pop rsi
18007b41a: ret 
18007b41b: int3 
18007b41c: int3 
18007b41d: int3 
18007b41e: int3 
18007b41f: int3 
18007b420: mov qword ptr [rsp + 8], rbx
18007b425: mov qword ptr [rsp + 0x18], rsi
18007b42a: push rdi
18007b42b: sub rsp, 0x230
18007b432: mov rax, qword ptr [rip + 0x56307]
18007b439: xor rax, rsp
18007b43c: mov qword ptr [rsp + 0x220], rax
18007b444: mov rbx, rdx
18007b447: xor esi, esi
18007b449: mov dword ptr [rsp + 0x34], esi
18007b44d: xor dil, dil
18007b450: mov byte ptr [rsp + 0x30], dil
18007b455: xorps xmm0, xmm0
18007b458: movups xmmword ptr [rsp + 0xe0], xmm0
18007b460: movups xmmword ptr [rsp + 0xf0], xmm0
18007b468: movups xmmword ptr [rsp + 0x100], xmm0
18007b470: movups xmmword ptr [rsp + 0x110], xmm0
18007b478: xor edx, edx
18007b47a: mov r8d, 0x100
18007b480: lea rcx, [rsp + 0x120]
18007b488: call 0x1800938e0
18007b48d: xorps xmm0, xmm0
18007b490: movups xmmword ptr [rsp + 0x40], xmm0
18007b495: mov qword ptr [rsp + 0x50], rsi
18007b49a: mov qword ptr [rsp + 0x58], rsi
18007b49f: lea r8d, [rsi + 8]
18007b4a3: lea rdx, [rip + 0x2cbd6]
18007b4aa: lea rcx, [rsp + 0x40]
18007b4af: call 0x18000b150
18007b4b4: lea rdx, [rsp + 0x40]
18007b4b9: lea rcx, [rsp + 0x90]
18007b4c1: call qword ptr [rip + 0x2a691]
18007b4c7: nop 
18007b4c8: mov word ptr [rsp + 0xe0], 0x1206
18007b4d2: mov dword ptr [rsp + 0x20], 0x100
18007b4da: lea r9, [rsp + 0x120]
18007b4e2: lea r8d, [rsi + 0x40]
18007b4e6: lea rdx, [rsp + 0xe0]
18007b4ee: lea rcx, [rsp + 0x90]
18007b4f6: call qword ptr [rip + 0x2a454]
18007b4fc: test al, al
18007b4fe: je 0x18007b6a6
18007b504: cmp byte ptr [rsp + 0x120], dil
18007b50c: jne 0x18007b52d
18007b50e: mov dil, 1
18007b511: movzx ecx, byte ptr [rsp + 0x122]
18007b519: shl ecx, 8
18007b51c: movzx eax, byte ptr [rsp + 0x121]
18007b524: or ecx, eax
18007b526: mov dword ptr [rbx], ecx
18007b528: jmp 0x18007b6a6
18007b52d: call qword ptr [rip + 0x2a9bd]
18007b533: mov rdx, rax
18007b536: lea rcx, [rsp + 0x80]
18007b53e: call qword ptr [rip + 0x2a98c]
18007b544: nop 
18007b545: mov edx, 0x9c40
18007b54a: lea rcx, [rsp + 0x80]
18007b552: call qword ptr [rip + 0x2a980]
18007b558: test al, al
18007b55a: je 0x18007b690
18007b560: call qword ptr [rip + 0x2a97a]
18007b566: mov rbx, rax
18007b569: lea rdx, [rip + 0x34cf8]
18007b570: mov rcx, rax
18007b573: call 0x18000ac90
18007b578: lea rdx, [rip + 0x2c8e9]
18007b57f: mov rcx, rax
18007b582: call 0x18000ac90
18007b587: lea rdx, [rip + 0x34caa]
18007b58e: mov rcx, rax
18007b591: call 0x18000ac90
18007b596: lea rdx, [rip + 0x2c89b]
18007b59d: mov rcx, rax
18007b5a0: call 0x18000ac90
18007b5a5: nop 
18007b5a6: xorps xmm0, xmm0
18007b5a9: movups xmmword ptr [rsp + 0x60], xmm0
18007b5ae: movdqa xmm1, xmmword ptr [rip + 0x3678a]
18007b5b6: movdqu xmmword ptr [rsp + 0x70], xmm1
18007b5bc: mov word ptr [rsp + 0x60], si
18007b5c1: mov dword ptr [rsp + 0x34], 2
18007b5c9: movups xmmword ptr [rsp + 0x40], xmm0
18007b5ce: mov ecx, dword ptr [rbx + 0x78]
18007b5d1: mov eax, ecx
18007b5d3: and al, 0x22
18007b5d5: cmp al, 2
18007b5d7: je 0x18007b60c
18007b5d9: mov rax, qword ptr [rbx + 0x48]
18007b5dd: mov r8, qword ptr [rax]
18007b5e0: test r8, r8
18007b5e3: je 0x18007b60c
18007b5e5: mov rax, qword ptr [rbx + 0x28]
18007b5e9: mov rdx, qword ptr [rax]
18007b5ec: mov qword ptr [rsp + 0x38], r8
18007b5f1: lea rax, [rbx + 0x70]
18007b5f5: lea rcx, [rsp + 0x38]
18007b5fa: cmp r8, qword ptr [rax]
18007b5fd: cmovb rcx, rax
18007b601: mov r8, qword ptr [rcx]
18007b604: sub r8, rdx
18007b607: sar r8, 1
18007b60a: jmp 0x18007b641
18007b60c: test cl, 4
18007b60f: jne 0x18007b637
18007b611: mov rax, qword ptr [rbx + 0x40]
18007b615: mov r8, qword ptr [rax]
18007b618: test r8, r8
18007b61b: je 0x18007b637
18007b61d: mov rax, qword ptr [rbx + 0x20]
18007b621: mov rdx, qword ptr [rax]
18007b624: mov rax, qword ptr [rbx + 0x58]
18007b628: movsxd rcx, dword ptr [rax]
18007b62b: lea r8, [r8 + rcx*2]
18007b62f: sub r8, rdx
18007b632: sar r8, 1
18007b635: jmp 0x18007b641
18007b637: mov r8, qword ptr [rsp + 0x48]
18007b63c: mov rdx, qword ptr [rsp + 0x40]
18007b641: test rdx, rdx
18007b644: je 0x18007b651
18007b646: lea rcx, [rsp + 0x60]
18007b64b: call 0x18000a2c0
18007b650: nop 
18007b651: lea rax, [rip + 0x34b68]
18007b658: mov qword ptr [rsp + 0x28], rax
18007b65d: mov dword ptr [rsp + 0x20], 0xc1
18007b665: lea r9, [rip + 0x348a4]
18007b66c: lea r8, [rsp + 0x60]
18007b671: mov edx, 0x9c40
18007b676: lea rcx, [rsp + 0x80]
18007b67e: call qword ptr [rip + 0x2a864]
18007b684: nop 
18007b685: lea rcx, [rsp + 0x60]
18007b68a: call 0x18000aa20
18007b68f: nop 
18007b690: lea rcx, [rsp + 0x80]
18007b698: call qword ptr [rip + 0x2a82a]
18007b69e: nop 
18007b69f: jmp 0x18007b6a6
18007b6a1: movzx edi, byte ptr [rsp + 0x30]
18007b6a6: lea rcx, [rsp + 0x90]
18007b6ae: call qword ptr [rip + 0x2a4ac]
18007b6b4: movzx eax, dil
18007b6b8: mov rcx, qword ptr [rsp + 0x220]
18007b6c0: xor rcx, rsp
18007b6c3: call 0x180092800
18007b6c8: lea r11, [rsp + 0x230]
18007b6d0: mov rbx, qword ptr [r11 + 0x10]
18007b6d4: mov rsi, qword ptr [r11 + 0x20]
18007b6d8: mov rsp, r11
18007b6db: pop rdi
18007b6dc: ret 
18007b6dd: int3 
18007b6de: int3 
18007b6df: int3 
18007b6e0: mov qword ptr [rsp + 8], rbx
18007b6e5: mov qword ptr [rsp + 0x10], rsi
18007b6ea: mov qword ptr [rsp + 0x18], rdi
18007b6ef: push r14
18007b6f1: sub rsp, 0x250
18007b6f8: mov rax, qword ptr [rip + 0x56041]
18007b6ff: xor rax, rsp
18007b702: mov qword ptr [rsp + 0x240], rax
18007b70a: xor r14d, r14d
18007b70d: mov edi, r14d
18007b710: mov dword ptr [rsp + 0x34], r14d
18007b715: mov byte ptr [rsp + 0x30], dil
18007b71a: xorps xmm0, xmm0
18007b71d: movups xmmword ptr [rsp + 0x100], xmm0
18007b725: movups xmmword ptr [rsp + 0x110], xmm0
18007b72d: movups xmmword ptr [rsp + 0x120], xmm0
18007b735: movups xmmword ptr [rsp + 0x130], xmm0
18007b73d: xor edx, edx
18007b73f: mov r8d, 0x100
18007b745: lea rcx, [rsp + 0x140]
18007b74d: call 0x1800938e0
18007b752: xorps xmm0, xmm0
18007b755: movups xmmword ptr [rsp + 0x78], xmm0
18007b75a: mov qword ptr [rsp + 0x88], r14
18007b762: mov qword ptr [rsp + 0x90], r14
18007b76a: lea r8d, [r14 + 8]
18007b76e: lea rdx, [rip + 0x2c90b]
18007b775: lea rcx, [rsp + 0x78]
18007b77a: call 0x18000b150
18007b77f: lea rdx, [rsp + 0x78]
18007b784: lea rcx, [rsp + 0xb0]
18007b78c: call qword ptr [rip + 0x2a3c6]
18007b792: nop 
18007b793: mov word ptr [rsp + 0x100], 0x1406
18007b79d: mov byte ptr [rsp + 0x102], 3
18007b7a5: mov dword ptr [rsp + 0x20], 0x100
18007b7ad: lea r9, [rsp + 0x140]
18007b7b5: lea r8d, [r14 + 0x40]
18007b7b9: lea rdx, [rsp + 0x100]
18007b7c1: lea rcx, [rsp + 0xb0]
18007b7c9: call qword ptr [rip + 0x2a181]
18007b7cf: test al, al
18007b7d1: je 0x18007bb40
18007b7d7: cmp byte ptr [rsp + 0x140], r14b
18007b7df: jne 0x18007bcf5
18007b7e5: call qword ptr [rip + 0x2a705]
18007b7eb: mov rdx, rax
18007b7ee: lea rcx, [rsp + 0x98]
18007b7f6: call qword ptr [rip + 0x2a6d4]
18007b7fc: nop 
18007b7fd: mov edx, 0x9c40
18007b802: lea rcx, [rsp + 0x98]
18007b80a: call qword ptr [rip + 0x2a6c8]
18007b810: test al, al
18007b812: je 0x18007b953
18007b818: call qword ptr [rip + 0x2a6c2]
18007b81e: mov rbx, rax
18007b821: lea rdx, [rip + 0x34ab8]
18007b828: mov rcx, rax
18007b82b: call 0x18000ac90
18007b830: lea rdx, [rip + 0x2c631]
18007b837: mov rcx, rax
18007b83a: call 0x18000ac90
18007b83f: lea rdx, [rip + 0x349c2]
18007b846: mov rcx, rax
18007b849: call 0x18000ac90
18007b84e: lea rdx, [rip + 0x2c5e3]
18007b855: mov rcx, rax
18007b858: call 0x18000ac90
18007b85d: nop 
18007b85e: xorps xmm0, xmm0
18007b861: movups xmmword ptr [rsp + 0x40], xmm0
18007b866: movdqa xmm1, xmmword ptr [rip + 0x364d2]
18007b86e: movdqu xmmword ptr [rsp + 0x50], xmm1
18007b874: mov word ptr [rsp + 0x40], r14w
18007b87a: mov dword ptr [rsp + 0x34], 2
18007b882: movups xmmword ptr [rsp + 0x60], xmm0
18007b887: mov ecx, dword ptr [rbx + 0x78]
18007b88a: mov eax, ecx
18007b88c: and al, 0x22
18007b88e: cmp al, 2
18007b890: je 0x18007b8c5
18007b892: mov rax, qword ptr [rbx + 0x48]
18007b896: mov r8, qword ptr [rax]
18007b899: test r8, r8
18007b89c: je 0x18007b8c5
18007b89e: mov rax, qword ptr [rbx + 0x28]
18007b8a2: mov rdx, qword ptr [rax]
18007b8a5: mov qword ptr [rsp + 0x38], r8
18007b8aa: lea rax, [rbx + 0x70]
18007b8ae: lea rcx, [rsp + 0x38]
18007b8b3: cmp r8, qword ptr [rax]
18007b8b6: cmovb rcx, rax
18007b8ba: mov r8, qword ptr [rcx]
18007b8bd: sub r8, rdx
18007b8c0: sar r8, 1
18007b8c3: jmp 0x18007b8fa
18007b8c5: test cl, 4
18007b8c8: jne 0x18007b8f0
18007b8ca: mov rax, qword ptr [rbx + 0x40]
18007b8ce: mov r8, qword ptr [rax]
18007b8d1: test r8, r8
18007b8d4: je 0x18007b8f0
18007b8d6: mov rax, qword ptr [rbx + 0x20]
18007b8da: mov rdx, qword ptr [rax]
18007b8dd: mov rax, qword ptr [rbx + 0x58]
18007b8e1: movsxd rcx, dword ptr [rax]
18007b8e4: lea r8, [r8 + rcx*2]
18007b8e8: sub r8, rdx
18007b8eb: sar r8, 1
18007b8ee: jmp 0x18007b8fa
18007b8f0: mov r8, qword ptr [rsp + 0x68]
18007b8f5: mov rdx, qword ptr [rsp + 0x60]
18007b8fa: test rdx, rdx
18007b8fd: je 0x18007b90a
18007b8ff: lea rcx, [rsp + 0x40]
18007b904: call 0x18000a2c0
18007b909: nop 
18007b90a: mov edi, 1
18007b90f: mov dword ptr [rsp + 0x34], edi
18007b913: lea rsi, [rip + 0x349f6]
18007b91a: mov qword ptr [rsp + 0x28], rsi
18007b91f: mov dword ptr [rsp + 0x20], 0xd4
18007b927: lea r9, [rip + 0x345e2]
18007b92e: lea r8, [rsp + 0x40]
18007b933: mov edx, 0x9c40
18007b938: lea rcx, [rsp + 0x98]
18007b940: call qword ptr [rip + 0x2a5a2]
18007b946: nop 
18007b947: lea rcx, [rsp + 0x40]
18007b94c: call 0x18000aa20
18007b951: jmp 0x18007b95a
18007b953: lea rsi, [rip + 0x349b6]
18007b95a: lea rcx, [rsp + 0x98]
18007b962: call qword ptr [rip + 0x2a560]
18007b968: nop 
18007b969: jmp 0x18007b979
18007b96b: xor r14d, r14d
18007b96e: lea rsi, [rip + 0x3499b]
18007b975: mov edi, dword ptr [rsp + 0x34]
18007b979: mov word ptr [rsp + 0x100], 0x1106
18007b983: mov byte ptr [rsp + 0x102], 0xf
18007b98b: mov dword ptr [rsp + 0x20], 0x100
18007b993: lea r9, [rsp + 0x140]
18007b99b: mov r8d, 0x40
18007b9a1: lea rdx, [rsp + 0x100]
18007b9a9: lea rcx, [rsp + 0xb0]
18007b9b1: call qword ptr [rip + 0x29f99]
18007b9b7: test al, al
18007b9b9: je 0x18007bb40
18007b9bf: cmp byte ptr [rsp + 0x140], 0
18007b9c7: jne 0x18007bb7f
18007b9cd: mov byte ptr [rsp + 0x30], 1
18007b9d2: call qword ptr [rip + 0x2a518]
18007b9d8: mov rdx, rax
18007b9db: lea rcx, [rsp + 0x98]
18007b9e3: call qword ptr [rip + 0x2a4e7]
18007b9e9: nop 
18007b9ea: mov edx, 0x9c40
18007b9ef: lea rcx, [rsp + 0x98]
18007b9f7: call qword ptr [rip + 0x2a4db]
18007b9fd: test al, al
18007b9ff: je 0x18007bb31
18007ba05: call qword ptr [rip + 0x2a4d5]
18007ba0b: mov rbx, rax
18007ba0e: lea rdx, [rip + 0x3487b]
18007ba15: mov rcx, rax
18007ba18: call 0x18000ac90
18007ba1d: lea rdx, [rip + 0x2c444]
18007ba24: mov rcx, rax
18007ba27: call 0x18000ac90
18007ba2c: lea rdx, [rip + 0x347d5]
18007ba33: mov rcx, rax
18007ba36: call 0x18000ac90
18007ba3b: lea rdx, [rip + 0x2c3f6]
18007ba42: mov rcx, rax
18007ba45: call 0x18000ac90
18007ba4a: nop 
18007ba4b: xorps xmm0, xmm0
18007ba4e: movups xmmword ptr [rsp + 0x40], xmm0
18007ba53: movdqa xmm1, xmmword ptr [rip + 0x362e5]
18007ba5b: movdqu xmmword ptr [rsp + 0x50], xmm1
18007ba61: mov word ptr [rsp + 0x40], r14w
18007ba67: bts edi, 7
18007ba6b: mov dword ptr [rsp + 0x34], edi
18007ba6f: movups xmmword ptr [rsp + 0x60], xmm0
18007ba74: mov ecx, dword ptr [rbx + 0x78]
18007ba77: test cl, 2
18007ba7a: je 0x18007ba81
18007ba7c: test cl, 0x20
18007ba7f: je 0x18007bab4
18007ba81: mov rax, qword ptr [rbx + 0x48]
18007ba85: mov r8, qword ptr [rax]
18007ba88: test r8, r8
18007ba8b: je 0x18007bab4
18007ba8d: mov rax, qword ptr [rbx + 0x28]
18007ba91: mov rdx, qword ptr [rax]
18007ba94: mov qword ptr [rsp + 0x38], r8
18007ba99: lea rax, [rbx + 0x70]
18007ba9d: lea rcx, [rsp + 0x38]
18007baa2: cmp r8, qword ptr [rax]
18007baa5: cmovb rcx, rax
18007baa9: mov r8, qword ptr [rcx]
18007baac: sub r8, rdx
18007baaf: sar r8, 1
18007bab2: jmp 0x18007bae9
18007bab4: test cl, 4
18007bab7: jne 0x18007badf
18007bab9: mov rax, qword ptr [rbx + 0x40]
18007babd: mov r8, qword ptr [rax]
18007bac0: test r8, r8
18007bac3: je 0x18007badf
18007bac5: mov rax, qword ptr [rbx + 0x20]
18007bac9: mov rdx, qword ptr [rax]
18007bacc: mov rax, qword ptr [rbx + 0x58]
18007bad0: movsxd rcx, dword ptr [rax]
18007bad3: lea r8, [r8 + rcx*2]
18007bad7: sub r8, rdx
18007bada: sar r8, 1
18007badd: jmp 0x18007bae9
18007badf: mov r8, qword ptr [rsp + 0x68]
18007bae4: mov rdx, qword ptr [rsp + 0x60]
18007bae9: test rdx, rdx
18007baec: je 0x18007baf9
18007baee: lea rcx, [rsp + 0x40]
18007baf3: call 0x18000a2c0
18007baf8: nop 
18007baf9: mov qword ptr [rsp + 0x28], rsi
18007bafe: mov dword ptr [rsp + 0x20], 0xdb
18007bb06: lea r9, [rip + 0x34403]
18007bb0d: lea r8, [rsp + 0x40]
18007bb12: mov edx, 0x9c40
18007bb17: lea rcx, [rsp + 0x98]
18007bb1f: call qword ptr [rip + 0x2a3c3]
18007bb25: nop 
18007bb26: lea rcx, [rsp + 0x40]
18007bb2b: call 0x18000aa20
18007bb30: nop 
18007bb31: lea rcx, [rsp + 0x98]
18007bb39: call qword ptr [rip + 0x2a389]
18007bb3f: nop 
18007bb40: lea rcx, [rsp + 0xb0]
18007bb48: call qword ptr [rip + 0x2a012]
18007bb4e: movzx eax, byte ptr [rsp + 0x30]
18007bb53: mov rcx, qword ptr [rsp + 0x240]
18007bb5b: xor rcx, rsp
18007bb5e: call 0x180092800
18007bb63: lea r11, [rsp + 0x250]
18007bb6b: mov rbx, qword ptr [r11 + 0x10]
18007bb6f: mov rsi, qword ptr [r11 + 0x18]
18007bb73: mov rdi, qword ptr [r11 + 0x20]
18007bb77: mov rsp, r11
18007bb7a: pop r14
18007bb7c: ret 
18007bb7d: jmp 0x18007bb40
18007bb7f: call qword ptr [rip + 0x2a36b]
18007bb85: mov rdx, rax
18007bb88: lea rcx, [rsp + 0x98]
18007bb90: call qword ptr [rip + 0x2a33a]
18007bb96: nop 
18007bb97: mov edx, 0x9c40
18007bb9c: lea rcx, [rsp + 0x98]
18007bba4: call qword ptr [rip + 0x2a32e]
18007bbaa: test al, al
18007bbac: je 0x18007bcdd
18007bbb2: call qword ptr [rip + 0x2a328]
18007bbb8: mov rbx, rax
18007bbbb: lea rdx, [rip + 0x346f6]
18007bbc2: mov rcx, rax
18007bbc5: call 0x18000ac90
18007bbca: lea rdx, [rip + 0x2c297]
18007bbd1: mov rcx, rax
18007bbd4: call 0x18000ac90
18007bbd9: lea rdx, [rip + 0x34628]
18007bbe0: mov rcx, rax
18007bbe3: call 0x18000ac90
18007bbe8: lea rdx, [rip + 0x2c249]
18007bbef: mov rcx, rax
18007bbf2: call 0x18000ac90
18007bbf7: nop 
18007bbf8: xorps xmm0, xmm0
18007bbfb: movups xmmword ptr [rsp + 0x40], xmm0
18007bc00: movdqa xmm1, xmmword ptr [rip + 0x36138]
18007bc08: movdqu xmmword ptr [rsp + 0x50], xmm1
18007bc0e: mov word ptr [rsp + 0x40], r14w
18007bc14: or edi, 0x20
18007bc17: mov dword ptr [rsp + 0x34], edi
18007bc1b: movups xmmword ptr [rsp + 0x60], xmm0
18007bc20: mov ecx, dword ptr [rbx + 0x78]
18007bc23: test cl, 2
18007bc26: je 0x18007bc2d
18007bc28: test cl, 0x20
18007bc2b: je 0x18007bc60
18007bc2d: mov rax, qword ptr [rbx + 0x48]
18007bc31: mov r8, qword ptr [rax]
18007bc34: test r8, r8
18007bc37: je 0x18007bc60
18007bc39: mov rax, qword ptr [rbx + 0x28]
18007bc3d: mov rdx, qword ptr [rax]
18007bc40: mov qword ptr [rsp + 0x38], r8
18007bc45: lea rax, [rbx + 0x70]
18007bc49: lea rcx, [rsp + 0x38]
18007bc4e: cmp r8, qword ptr [rax]
18007bc51: cmovb rcx, rax
18007bc55: mov r8, qword ptr [rcx]
18007bc58: sub r8, rdx
18007bc5b: sar r8, 1
18007bc5e: jmp 0x18007bc95
18007bc60: test cl, 4
18007bc63: jne 0x18007bc8b
18007bc65: mov rax, qword ptr [rbx + 0x40]
18007bc69: mov r8, qword ptr [rax]
18007bc6c: test r8, r8
18007bc6f: je 0x18007bc8b
18007bc71: mov rax, qword ptr [rbx + 0x20]
18007bc75: mov rdx, qword ptr [rax]
18007bc78: mov rax, qword ptr [rbx + 0x58]
18007bc7c: movsxd rcx, dword ptr [rax]
18007bc7f: lea r8, [r8 + rcx*2]
18007bc83: sub r8, rdx
18007bc86: sar r8, 1
18007bc89: jmp 0x18007bc95
18007bc8b: mov r8, qword ptr [rsp + 0x68]
18007bc90: mov rdx, qword ptr [rsp + 0x60]
18007bc95: test rdx, rdx
18007bc98: je 0x18007bca5
18007bc9a: lea rcx, [rsp + 0x40]
18007bc9f: call 0x18000a2c0
18007bca4: nop 
18007bca5: mov qword ptr [rsp + 0x28], rsi
18007bcaa: mov dword ptr [rsp + 0x20], 0xdd
18007bcb2: lea r9, [rip + 0x34257]
18007bcb9: lea r8, [rsp + 0x40]
18007bcbe: mov edx, 0x9c40
18007bcc3: lea rcx, [rsp + 0x98]
18007bccb: call qword ptr [rip + 0x2a217]
18007bcd1: nop 
18007bcd2: lea rcx, [rsp + 0x40]
18007bcd7: call 0x18000aa20
18007bcdc: nop 
18007bcdd: lea rcx, [rsp + 0x98]
18007bce5: call qword ptr [rip + 0x2a1dd]
18007bceb: jmp 0x18007bb40
18007bcf0: jmp 0x18007bb40
18007bcf5: call qword ptr [rip + 0x2a1f5]
18007bcfb: mov rdx, rax
18007bcfe: lea rcx, [rsp + 0x98]
18007bd06: call qword ptr [rip + 0x2a1c4]
18007bd0c: nop 
18007bd0d: mov edx, 0x9c40
18007bd12: lea rcx, [rsp + 0x98]
18007bd1a: call qword ptr [rip + 0x2a1b8]
18007bd20: test al, al
18007bd22: je 0x18007be59
18007bd28: call qword ptr [rip + 0x2a1b2]
18007bd2e: mov rbx, rax
18007bd31: lea rdx, [rip + 0x34690]
18007bd38: mov rcx, rax
18007bd3b: call 0x18000ac90
18007bd40: lea rdx, [rip + 0x2c121]
18007bd47: mov rcx, rax
18007bd4a: call 0x18000ac90
18007bd4f: lea rdx, [rip + 0x344b2]
18007bd56: mov rcx, rax
18007bd59: call 0x18000ac90
18007bd5e: lea rdx, [rip + 0x2c0d3]
18007bd65: mov rcx, rax
18007bd68: call 0x18000ac90
18007bd6d: nop 
18007bd6e: xorps xmm0, xmm0
18007bd71: movups xmmword ptr [rsp + 0x40], xmm0
18007bd76: movdqa xmm1, xmmword ptr [rip + 0x35fc2]
18007bd7e: movdqu xmmword ptr [rsp + 0x50], xmm1
18007bd84: mov word ptr [rsp + 0x40], r14w
18007bd8a: mov dword ptr [rsp + 0x34], 8
18007bd92: movups xmmword ptr [rsp + 0x60], xmm0
18007bd97: mov ecx, dword ptr [rbx + 0x78]
18007bd9a: mov eax, ecx
18007bd9c: and al, 0x22
18007bd9e: cmp al, 2
18007bda0: je 0x18007bdd5
18007bda2: mov rax, qword ptr [rbx + 0x48]
18007bda6: mov r8, qword ptr [rax]
18007bda9: test r8, r8
18007bdac: je 0x18007bdd5
18007bdae: mov rax, qword ptr [rbx + 0x28]
18007bdb2: mov rdx, qword ptr [rax]
18007bdb5: mov qword ptr [rsp + 0x38], r8
18007bdba: lea rax, [rbx + 0x70]
18007bdbe: lea rcx, [rsp + 0x38]
18007bdc3: cmp r8, qword ptr [rax]
18007bdc6: cmovb rcx, rax
18007bdca: mov r8, qword ptr [rcx]
18007bdcd: sub r8, rdx
18007bdd0: sar r8, 1
18007bdd3: jmp 0x18007be0a
18007bdd5: test cl, 4
18007bdd8: jne 0x18007be00
18007bdda: mov rax, qword ptr [rbx + 0x40]
18007bdde: mov r8, qword ptr [rax]
18007bde1: test r8, r8
18007bde4: je 0x18007be00
18007bde6: mov rax, qword ptr [rbx + 0x20]
18007bdea: mov rdx, qword ptr [rax]
18007bded: mov rax, qword ptr [rbx + 0x58]
18007bdf1: movsxd rcx, dword ptr [rax]
18007bdf4: lea r8, [r8 + rcx*2]
18007bdf8: sub r8, rdx
18007bdfb: sar r8, 1
18007bdfe: jmp 0x18007be0a
18007be00: mov r8, qword ptr [rsp + 0x68]
18007be05: mov rdx, qword ptr [rsp + 0x60]
18007be0a: test rdx, rdx
18007be0d: je 0x18007be1a
18007be0f: lea rcx, [rsp + 0x40]
18007be14: call 0x18000a2c0
18007be19: nop 
18007be1a: lea rsi, [rip + 0x344ef]
18007be21: mov qword ptr [rsp + 0x28], rsi
18007be26: mov dword ptr [rsp + 0x20], 0xe1
18007be2e: lea r9, [rip + 0x340db]
18007be35: lea r8, [rsp + 0x40]
18007be3a: mov edx, 0x9c40
18007be3f: lea rcx, [rsp + 0x98]
18007be47: call qword ptr [rip + 0x2a09b]
18007be4d: nop 
18007be4e: lea rcx, [rsp + 0x40]
18007be53: call 0x18000aa20
18007be58: nop 
18007be59: lea rcx, [rsp + 0x98]
18007be61: call qword ptr [rip + 0x2a061]
18007be67: jmp 0x18007bb40
18007be6c: int3 
18007be6d: int3 
18007be6e: int3 
18007be6f: int3 
18007be70: mov qword ptr [rsp + 0x18], rbx
18007be75: push rsi
18007be76: push rdi
18007be77: push r12
18007be79: push r14
18007be7b: push r15
18007be7d: sub rsp, 0x260
18007be84: mov rax, qword ptr [rip + 0x558b5]
18007be8b: xor rax, rsp
18007be8e: mov qword ptr [rsp + 0x250], rax
18007be96: mov r12, rdx
18007be99: mov r14, rcx
18007be9c: mov qword ptr [rsp + 0x80], rcx
18007bea4: mov qword ptr [rsp + 0x38], rdx
18007bea9: xor edi, edi
18007beab: mov dword ptr [rsp + 0x34], edi
18007beaf: xor r15b, r15b
18007beb2: mov byte ptr [rsp + 0x30], r15b
18007beb7: xorps xmm0, xmm0
18007beba: movups xmmword ptr [rsp + 0x88], xmm0
18007bec2: mov qword ptr [rsp + 0x98], rdi
18007beca: mov qword ptr [rsp + 0xa0], rdi
18007bed2: lea r8d, [rdi + 8]
18007bed6: lea rdx, [rip + 0x2c1a3]
18007bedd: lea rcx, [rsp + 0x88]
18007bee5: call 0x18000b150
18007beea: lea rdx, [rsp + 0x88]
18007bef2: lea rcx, [rsp + 0xc0]
18007befa: call qword ptr [rip + 0x29c58]
18007bf00: nop 
18007bf01: xorps xmm0, xmm0
18007bf04: movups xmmword ptr [rsp + 0x110], xmm0
18007bf0c: movups xmmword ptr [rsp + 0x120], xmm0
18007bf14: movups xmmword ptr [rsp + 0x130], xmm0
18007bf1c: movups xmmword ptr [rsp + 0x140], xmm0
18007bf24: xor edx, edx
18007bf26: mov r8d, 0x100
18007bf2c: lea rcx, [rsp + 0x150]
18007bf34: call 0x1800938e0
18007bf39: mov word ptr [rsp + 0x110], 0x1103
18007bf43: mov dword ptr [rsp + 0x20], 0x100
18007bf4b: lea r9, [rsp + 0x150]
18007bf53: lea r8d, [rdi + 0x40]
18007bf57: lea rdx, [rsp + 0x110]
18007bf5f: lea rcx, [rsp + 0xc0]
18007bf67: call qword ptr [rip + 0x299e3]
18007bf6d: test al, al
18007bf6f: je 0x18007c3be
18007bf75: cmp byte ptr [rsp + 0x150], r15b
18007bf7d: jne 0x18007c208
18007bf83: call qword ptr [rip + 0x29f67]
18007bf89: mov rdx, rax
18007bf8c: lea rcx, [rsp + 0xb0]
18007bf94: call qword ptr [rip + 0x29f36]
18007bf9a: nop 
18007bf9b: mov edx, 0x9c40
18007bfa0: lea rcx, [rsp + 0xb0]
18007bfa8: call qword ptr [rip + 0x29f2a]
18007bfae: test al, al
18007bfb0: je 0x18007c117
18007bfb6: call qword ptr [rip + 0x29f24]
18007bfbc: mov rbx, rax
18007bfbf: lea rdx, [rip + 0x3438a]
18007bfc6: mov rcx, rax
18007bfc9: call 0x18000ac90
18007bfce: movzx edx, byte ptr [rsp + 0x151]
18007bfd6: mov rcx, rax
18007bfd9: call qword ptr [rip + 0x295d9]
18007bfdf: lea rdx, [rip + 0x2ca82]
18007bfe6: mov rcx, rax
18007bfe9: call 0x18000ac90
18007bfee: movzx edx, byte ptr [rsp + 0x152]
18007bff6: mov rcx, rax
18007bff9: call qword ptr [rip + 0x295b9]
18007bfff: lea rdx, [rip + 0x2be62]
18007c006: mov rcx, rax
18007c009: call 0x18000ac90
18007c00e: lea rdx, [rip + 0x343db]
18007c015: mov rcx, rax
18007c018: call 0x18000ac90
18007c01d: lea rdx, [rip + 0x2be14]
18007c024: mov rcx, rax
18007c027: call 0x18000ac90
18007c02c: nop 
18007c02d: xorps xmm0, xmm0
18007c030: movups xmmword ptr [rsp + 0x58], xmm0
18007c035: movdqa xmm1, xmmword ptr [rip + 0x35d03]
18007c03d: movdqu xmmword ptr [rsp + 0x68], xmm1
18007c043: mov word ptr [rsp + 0x58], di
18007c048: mov dword ptr [rsp + 0x34], 8
18007c050: movups xmmword ptr [rsp + 0x40], xmm0
18007c055: mov ecx, dword ptr [rbx + 0x78]
18007c058: mov eax, ecx
18007c05a: and al, 0x22
18007c05c: cmp al, 2
18007c05e: je 0x18007c093
18007c060: mov rax, qword ptr [rbx + 0x48]
18007c064: mov r8, qword ptr [rax]
18007c067: test r8, r8
18007c06a: je 0x18007c093
18007c06c: mov rax, qword ptr [rbx + 0x28]
18007c070: mov rdx, qword ptr [rax]
18007c073: mov qword ptr [rsp + 0x78], r8
18007c078: lea rax, [rbx + 0x70]
18007c07c: lea rcx, [rsp + 0x78]
18007c081: cmp r8, qword ptr [rax]
18007c084: cmovb rcx, rax
18007c088: mov r8, qword ptr [rcx]
18007c08b: sub r8, rdx
18007c08e: sar r8, 1
18007c091: jmp 0x18007c0c8
18007c093: test cl, 4
18007c096: jne 0x18007c0be
18007c098: mov rax, qword ptr [rbx + 0x40]
18007c09c: mov r8, qword ptr [rax]
18007c09f: test r8, r8
18007c0a2: je 0x18007c0be
18007c0a4: mov rax, qword ptr [rbx + 0x20]
18007c0a8: mov rdx, qword ptr [rax]
18007c0ab: mov rax, qword ptr [rbx + 0x58]
18007c0af: movsxd rcx, dword ptr [rax]
18007c0b2: lea r8, [r8 + rcx*2]
18007c0b6: sub r8, rdx
18007c0b9: sar r8, 1
18007c0bc: jmp 0x18007c0c8
18007c0be: mov r8, qword ptr [rsp + 0x48]
18007c0c3: mov rdx, qword ptr [rsp + 0x40]
18007c0c8: test rdx, rdx
18007c0cb: je 0x18007c0d8
18007c0cd: lea rcx, [rsp + 0x58]
18007c0d2: call 0x18000a2c0
18007c0d7: nop 
18007c0d8: lea rax, [rip + 0x34291]
18007c0df: mov qword ptr [rsp + 0x28], rax
18007c0e4: mov dword ptr [rsp + 0x20], 0xf2
18007c0ec: lea r9, [rip + 0x33e1d]
18007c0f3: lea r8, [rsp + 0x58]
18007c0f8: mov edx, 0x9c40
