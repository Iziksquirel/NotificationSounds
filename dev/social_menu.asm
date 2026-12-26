; The "Notifications" entry of the game's SOCIAL menu. Build: nasm -f bin social_menu.asm -o social_menu.bin
; tools: build_menu.py turns the result into src/SocialMenuCode.cs. The plugin fills in the table at the end.
;
; The game keeps a menu as a state (62h = SOCIAL) and asks one function for the list of entry codes of that state.
; Codes used here are new: 40h Notifications, 41h-43h the three switches.
;   notes +0   1 while the three switches are shown in place of the SOCIAL entries
;   notes +1   party invites on, +2 tells on, +3 card requests on
;   notes +8   the cursor's row before Notifications was opened
bits 64
default rel
STATE   equ 0x51D6
OPEN    equ 0x3408                      ; -1 when no further window is open
CURSOR  equ 0x45D0 + 0x62*8

        dd list, select, help, label, title, cancel, table - $$   ; offsets for the plugin
        align 16
; end of the function that makes the list. rdi = menu, r15d = state asked for, [rbp-20h] = list (capacity, pointer, count)
list:   mov r12, [notes]
        cmp word [rdi+STATE], 0x62
        jne .leave
        cmp r15d, 0x62
        jne .done
        cmp byte [r12], 0
        jne .open
        mov bl, 0x40
        call add
        jmp .done
.open:  mov qword [rbp-0x10], 0
        mov bl, 0x41
        call add
        mov bl, 0x42
        call add
        mov bl, 0x43
        call add
        jmp .done
.leave: mov byte [r12], 0
.done:  mov rax, [rbp-0x10]
        mov [rsi+0x10], rax
        movaps xmm0, [rbp-0x20]
        jmp [list_back]

add:    sub rsp, 0x28
        mov rax, [rbp-0x10]
        cmp rax, [rbp-0x20]
        jne .room
        lea rcx, [rbp-0x20]
        call [grow]
.room:  mov rax, [rbp-0x10]
        mov rcx, [rbp-0x18]
        mov [rcx+rax], bl
        inc qword [rbp-0x10]
        add rsp, 0x28
        ret

; confirm was pressed. rsi = menu, bl = code
select: lea eax, [rbx-0x40]
        cmp al, 3
        ja .game
        mov r14, [notes]
        mov rcx, rsi
        mov edx, 0x12
        call [sound]
        cmp bl, 0x40
        jne .switch
        mov rax, [rsi+CURSOR]
        mov [r14+8], rax
        mov qword [rsi+CURSOR], 0
        mov byte [r14], 1
        jmp [select_opened]
.switch: movzx eax, bl
        and eax, 3
        xor byte [r14+rax], 1
        jmp [select_end]
.game:  movzx edi, bl
        cmp word [rsi+0x51A4], 0
        jmp [select_back]

; the help line. eax = code
help:   lea ecx, [rax-0x40]
        cmp ecx, 3
        ja .game
        lea rdx, [help1]
        mov eax, help1.end - help1
        test ecx, ecx
        jz .mine
        lea rdx, [help2]
        mov eax, help2.end - help2
.mine:  jmp [help_mine]
.game:  mov eax, eax
        mov rcx, [help_table]
        jmp [help_back]

; an entry's text. rcx = where the string goes, r8b = code
label:  lea eax, [r8-0x40]
        cmp al, 3
        ja .game
        movzx eax, al
        test eax, eax
        jz string
        mov r9, [notes]
        cmp byte [r9+rax], 0
        setne r9b
        movzx r9d, r9b
        lea eax, [rax*2+r9-1]
        jmp string
.game:  push rsi
        sub rsp, 0x20
        mov rsi, rcx
        cmp r8b, 0x1A
        jmp [label_back]

; the window's title. rcx = where the string goes, dl = code (1 = SOCIAL)
title:  cmp dl, 1
        jne .game
        mov rax, [notes]
        cmp byte [rax], 0
        je .game
        xor eax, eax
        jmp string
.game:  jmp [title_game]

; makes the game's own kind of string from text number eax, and returns rcx
string: push rsi
        push rdi
        push rbx
        sub rsp, 0x20
        mov rsi, rcx
        lea rdi, [texts]
        shl eax, 5
        add rdi, rax
        movzx ebx, byte [rdi]
        xor edx, edx
        mov r8d, ebx
        call [alloc]
        test rax, rax
        jnz .got
        xor ebx, ebx
        lea eax, [rbx+1]
.got:   mov [rsi], rbx
        mov [rsi+8], rax
        mov [rsi+0x10], rbx
.copy:  test ebx, ebx
        jz .end
        mov cl, [rdi+rbx]
        mov [rax+rbx-1], cl
        dec ebx
        jmp .copy
.end:   mov rax, rsi
        add rsp, 0x20
        pop rbx
        pop rdi
        pop rsi
        ret

; cancel was pressed. rdi = menu
cancel: cmp qword [rdi+OPEN], -1
        jne .game
        cmp word [rdi+STATE], 0x62
        jne .game
        mov rax, [notes]
        cmp byte [rax], 0
        je .game
        mov byte [rax], 0
        mov rcx, [rax+8]
        mov [rdi+CURSOR], rcx
        mov dword [rdi+0x49E0], -2      ; opens the window again, as the game does after every change of menu
        mov qword [rdi+0x49A8], 0
        lea rax, [rdi+0x48F4]
        mov ecx, 12
.row:   mov word [rax], 0
        add rax, 0x10
        dec ecx
        jnz .row
        mov rcx, rdi
        mov edx, 0x13
        call [sound]
        jmp [cancel_end]
.game:  mov rcx, rdi
        mov edx, 0x13
        jmp [cancel_back]

help1:  db "Choose what plays a sound."
.end:
help2:  db "Turn this sound on or off."
.end:
%macro text 1
%%a:    db %%c - %%b
%%b:    db %1
%%c:    times 32 - ($ - %%a) db 0
%endmacro
        align 16
texts:  text "Notifications"
        text "Party Invites: Off"
        text "Party Invites: On"
        text "Tells: Off"
        text "Tells: On"
        text "Card Requests: Off"
        text "Card Requests: On"
        align 8
table:
notes:          dq 0
grow:           dq 0
sound:          dq 0
alloc:          dq 0
list_back:      dq 0
select_opened:  dq 0
select_end:     dq 0
select_back:    dq 0
help_mine:      dq 0
help_table:     dq 0
help_back:      dq 0
label_back:     dq 0
title_game:     dq 0
cancel_end:     dq 0
cancel_back:    dq 0
