// Native AOT keeps the System.Single maths methods, so the binary imports the libm float functions.
// Built against glibc 2.43 or later, eight of them bind to new GLIBC_2.43 symbol versions, which the
// Debian 13 runtime image (glibc 2.41) does not have, so the binary cannot start there.
// The linker's --wrap sends the AOT code's calls here, and each wrapper calls the original x86-64
// version (GLIBC_2.2.5), which every glibc still exports.
#define COMPAT1(f)                                                   \
    float f##_glibc_compat(float);                                   \
    __asm__(".symver " #f "_glibc_compat," #f "@GLIBC_2.2.5");       \
    float __wrap_##f(float x);                                       \
    float __wrap_##f(float x) { return f##_glibc_compat(x); }

COMPAT1(acosf)
COMPAT1(acoshf)
COMPAT1(asinf)
COMPAT1(atanhf)
COMPAT1(coshf)
COMPAT1(log10f)
COMPAT1(sinhf)

float atan2f_glibc_compat(float, float);
__asm__(".symver atan2f_glibc_compat,atan2f@GLIBC_2.2.5");
float __wrap_atan2f(float y, float x);
float __wrap_atan2f(float y, float x) { return atan2f_glibc_compat(y, x); }
