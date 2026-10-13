#include "../../runtime-sdk/unreal/GameShield/Source/GameShield/Private/Platform/Mac/GameShieldMac.h"
#include <stdio.h>
int main() { const int attached = gameshield_debugger_attached(); printf("debugger-attached=%d\n", attached); return attached < 0 ? 1 : 0; }
