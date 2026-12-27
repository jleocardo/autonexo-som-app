// Carrega um plugin VST2 com a mesma sequência de chamadas do Equalizer APO
// (VSTPluginFilter.cpp), passa um WAV por ele e mede o tempo de cada bloco.
//
// Uso: hospedeiro plugin.dll entrada.wav saida.wav [bloco=480] [ganho_db=0]
//                 [Nome=valor ...] [chunk=simbolo:valor;simbolo:valor]
#include <windows.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <map>
#include <string>
#include <vector>

struct AEffect {
    int magic;
    intptr_t (*dispatcher)(AEffect*, int, int, intptr_t, void*, float);
    void (*process)(AEffect*, float**, float**, int);
    void (*setParameter)(AEffect*, int, float);
    float (*getParameter)(AEffect*, int);
    int numPrograms, numParams, numInputs, numOutputs, flags;
    void *ptr1, *ptr2;
    int initialDelay, empty3a, empty3b;
    float unknown;
    void *object, *user;
    int32_t uniqueID, version;
    void (*processReplacing)(AEffect*, float**, float**, int);
};

static float taxaAtual;

static intptr_t callback(AEffect*, int opcode, int, intptr_t, void* ptr, float) {
    switch (opcode) {
    case 1: return 2400;
    case 16: return (intptr_t)taxaAtual;
    case 23: return 2;
    case 33: strcpy((char*)ptr, "Equalizer APO"); return 1;
    }
    return 0;
}

static double agoraMs() {
    using namespace std::chrono;
    return duration<double, std::milli>(steady_clock::now().time_since_epoch()).count();
}

struct Wav {
    uint32_t taxa = 0;
    std::vector<float> canal[2];
};

static bool lerWav(const char* caminho, Wav& wav) {
    FILE* f = fopen(caminho, "rb");
    if (!f) return false;
    char id[4];
    uint32_t tamanho;
    uint16_t formato = 0, canais = 0, bits = 0;
    fseek(f, 12, SEEK_SET);
    while (fread(id, 1, 4, f) == 4 && fread(&tamanho, 4, 1, f) == 1) {
        if (!memcmp(id, "fmt ", 4)) {
            std::vector<uint8_t> d(tamanho);
            fread(d.data(), 1, tamanho, f);
            memcpy(&formato, &d[0], 2);
            memcpy(&canais, &d[2], 2);
            memcpy(&wav.taxa, &d[4], 4);
            memcpy(&bits, &d[14], 2);
        } else if (!memcmp(id, "data", 4)) {
            if (bits != 16 && bits != 32) break;
            std::vector<uint8_t> d(tamanho);
            fread(d.data(), 1, tamanho, f);
            size_t n = tamanho / (bits / 8) / canais;
            for (int c = 0; c < 2; c++)
                for (size_t i = 0; i < n; i++) {
                    size_t k = i * canais + std::min<int>(c, canais - 1);
                    wav.canal[c].push_back(
                        bits == 16 ? ((int16_t*)d.data())[k] / 32768.0f : ((float*)d.data())[k]);
                }
        } else {
            fseek(f, tamanho + (tamanho & 1), SEEK_CUR);
        }
    }
    fclose(f);
    return !wav.canal[0].empty();
}

static void gravarWav(const char* caminho, const Wav& wav) {
    FILE* f = fopen(caminho, "wb");
    uint32_t n = wav.canal[0].size(), dados = n * 8, riff = 36 + dados, dezesseis = 16,
             bytes = wav.taxa * 8;
    uint16_t formato = 3, canais = 2, alinhamento = 8, bits = 32;
    fwrite("RIFF", 1, 4, f); fwrite(&riff, 4, 1, f); fwrite("WAVEfmt ", 1, 8, f);
    fwrite(&dezesseis, 4, 1, f); fwrite(&formato, 2, 1, f); fwrite(&canais, 2, 1, f);
    fwrite(&wav.taxa, 4, 1, f); fwrite(&bytes, 4, 1, f); fwrite(&alinhamento, 2, 1, f);
    fwrite(&bits, 2, 1, f); fwrite("data", 1, 4, f); fwrite(&dados, 4, 1, f);
    for (uint32_t i = 0; i < n; i++)
        for (int c = 0; c < 2; c++) fwrite(&wav.canal[c][i], 4, 1, f);
    fclose(f);
}

int main(int argc, char** argv) {
    if (argc < 4) return 2;
    int bloco = 480;
    float ganho = 1;
    std::string chunk;
    std::map<std::string, float> parametros;
    for (int i = 4; i < argc; i++) {
        std::string a = argv[i];
        size_t p = a.find('=');
        std::string k = a.substr(0, p), v = a.substr(p + 1);
        if (k == "bloco") bloco = atoi(v.c_str());
        else if (k == "ganho_db") ganho = powf(10, atof(v.c_str()) / 20);
        else if (k == "chunk") {
            chunk.assign(1, '\0');  // seção de estados vazia
            for (char c : v + ";") chunk += (c == ':' || c == ';') ? '\0' : c;
            chunk += '\0';
        } else parametros[k] = atof(v.c_str());
    }
    Wav wav;
    if (!lerWav(argv[2], wav)) return printf("ERRO wav\n"), 1;
    taxaAtual = wav.taxa;

    double t0 = agoraMs();
    HMODULE dll = LoadLibraryA(argv[1]);
    if (!dll) return printf("ERRO LoadLibrary %lu\n", GetLastError()), 1;
    auto entrada = (AEffect * (*)(decltype(&callback))) GetProcAddress(dll, "VSTPluginMain");
    if (!entrada) return printf("ERRO sem VSTPluginMain\n"), 1;
    AEffect* e = entrada(callback);
    if (!e || e->magic != 0x56737450) return printf("ERRO magic\n"), 1;
    e->dispatcher(e, 0, 0, 0, nullptr, 0);
    e->dispatcher(e, 10, 0, 0, nullptr, taxaAtual);
    e->dispatcher(e, 11, 0, bloco, nullptr, 0);
    if (e->flags & (1 << 5)) {
        if (!chunk.empty())
            e->dispatcher(e, 24, 1, chunk.size(), chunk.data(), 0);
    } else {
        for (int i = 0; i < e->numParams; i++) {
            char nome[256] = "";
            e->dispatcher(e, 8, i, 0, nome, 0);
            auto it = parametros.find(nome);
            if (it != parametros.end()) e->setParameter(e, i, it->second);
        }
    }
    e->dispatcher(e, 12, 0, 1, nullptr, 0);
    e->dispatcher(e, 71, 0, 0, nullptr, 0);
    double carga = agoraMs() - t0;

    std::vector<double> tempos;
    Wav saida;
    saida.taxa = wav.taxa;
    std::vector<float> in[2], out[2];
    for (int c = 0; c < 2; c++) in[c].resize(bloco), out[c].resize(bloco);
    size_t total = wav.canal[0].size();
    for (size_t p = 0; p < total; p += bloco) {
        int n = (int)std::min<size_t>(bloco, total - p);
        for (int c = 0; c < 2; c++)
            for (int i = 0; i < n; i++) in[c][i] = wav.canal[c][p + i] * ganho;
        float *pi[2] = {in[0].data(), in[1].data()}, *po[2] = {out[0].data(), out[1].data()};
        double t = agoraMs();
        e->processReplacing(e, pi, po, n);
        tempos.push_back(agoraMs() - t);
        for (int c = 0; c < 2; c++) saida.canal[c].insert(saida.canal[c].end(), po[c], po[c] + n);
    }
    e->dispatcher(e, 72, 0, 0, nullptr, 0);
    e->dispatcher(e, 12, 0, 0, nullptr, 0);
    e->dispatcher(e, 1, 0, 0, nullptr, 0);
    gravarWav(argv[3], saida);

    std::sort(tempos.begin(), tempos.end());
    double soma = 0;
    for (double t : tempos) soma += t;
    double duracao = 1000.0 * bloco / wav.taxa;
    printf("carga_ms=%.0f bloco_ms=%.2f media_ms=%.3f p99_ms=%.3f max_ms=%.3f uso=%.1f%%\n", carga,
           duracao, soma / tempos.size(), tempos[tempos.size() * 99 / 100], tempos.back(),
           100 * soma / tempos.size() / duracao);
}
