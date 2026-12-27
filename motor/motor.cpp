/*
    AutonexoMotor: liga e desliga o Equalizer APO nos aparelhos de som, sem janela.

    Faz o mesmo que o Device Selector do Equalizer APO (DeviceSelector.cpp e
    DeviceTestThread.cpp, Copyright (C) 2024 Jonas Thedering), com as escolhas já feitas.

    This program is free software; you can redistribute it and/or modify it under the terms
    of the GNU General Public License as published by the Free Software Foundation; either
    version 2 of the License, or (at your option) any later version.
*/

#include "stdafx.h"

#include <objbase.h>

#include <chrono>
#include <map>
#include <memory>

#include "DeviceAPOInfo.h"
#include "ReceiveThread.h"
#include "helpers/RegistryHelper.h"
#include "helpers/ServiceHelper.h"
#include "helpers/StringHelper.h"

using namespace std;

enum Saida { OK = 0, ERRO = 1, USO = 2, PARCIAL = 3 };

typedef shared_ptr<DeviceAPOInfo> Aparelho;

static void registrar(const wstring& texto)
{
	string utf8 = StringHelper::toString(texto, CP_UTF8);
	printf("%s\n", utf8.c_str());
	fflush(stdout);
}

static wstring nome(const Aparelho& aparelho)
{
	return aparelho->getConnectionName() + L" (" + aparelho->getDeviceName() + L")";
}

static vector<Aparelho> aparelhos()
{
	vector<Aparelho> resultado;
	for (bool entrada : {false, true})
		for (const shared_ptr<AbstractAPOInfo>& info : DeviceAPOInfo::loadAllInfos(entrada))
			resultado.push_back(static_pointer_cast<DeviceAPOInfo>(info));
	return resultado;
}

// Valor de um campo de texto do JSON que o Equalizer APO manda, por exemplo
// {"deviceGuid": "{...}", "stage": "PreMix", "phase": "Initialize"}
static string campo(const string& json, const string& chave)
{
	smatch achado;
	if (regex_search(json, achado, regex("\"" + chave + "\"\\s*:\\s*\"([^\"]*)\"")))
		return achado[1];
	return "";
}

struct Teste
{
	Aparelho aparelho;
	vector<DeviceAPOInfo::InstallMode> restantes;
	DeviceAPOInfo::InstallMode melhorModo;
	int melhorNota = -1;
	bool preMix = false, preMixOriginal = false, posMix = false, posMixOriginal = false;

	void limpar()
	{
		const DeviceAPOInfo::InstallState& estado = aparelho->getSelectedInstallState();
		preMix = posMix = false;
		preMixOriginal = !estado.useOriginalAPOPreMix || aparelho->getOriginalAPOPreMix() == L"";
		posMixOriginal = !estado.useOriginalAPOPostMix || aparelho->getOriginalAPOPostMix() == L"";
	}

	bool completo() const
	{
		return preMix && preMixOriginal && (aparelho->isInput() || (posMix && posMixOriginal));
	}

	int nota() const { return preMix * 2 + posMix * 2 + preMixOriginal + posMixOriginal; }
};

static wstring modo(DeviceAPOInfo::InstallMode valor)
{
	switch (valor)
	{
	case DeviceAPOInfo::INSTALL_SFX_EFX:
		return L"SFX/EFX";
	case DeviceAPOInfo::INSTALL_SFX_MFX:
		return L"SFX/MFX";
	default:
		return L"LFX/GFX";
	}
}

// Espera o Equalizer APO avisar que carregou em cada aparelho.
static void ouvirRespostas(ReceiveThread& receptor, map<wstring, Teste>& testes)
{
	auto prazo = chrono::steady_clock::now() + chrono::seconds(4);
	string mensagem;
	while ((mensagem = receptor.waitUntil(prazo)) != "")
	{
		wstring guid = StringHelper::toLowerCase(StringHelper::toWString(campo(mensagem, "deviceGuid"), CP_UTF8));
		auto achado = testes.find(guid);
		if (achado == testes.end())
			continue;
		Teste& teste = achado->second;
		bool original = campo(mensagem, "phase") == "ChildAPO";
		if (campo(mensagem, "stage") == "PreMix")
			(original ? teste.preMixOriginal : teste.preMix) = true;
		else
			(original ? teste.posMixOriginal : teste.posMix) = true;

		bool todos = true;
		for (auto& par : testes)
			todos = todos && par.second.completo();
		if (todos)
			break;
	}
}

// Cada placa de som aceita o Equalizer APO de um jeito. Tenta os jeitos possíveis e fica
// com o que responder melhor. Devolve quantos aparelhos não responderam.
static int testarEAjustar(const vector<Aparelho>& lista)
{
	map<wstring, Teste> testes;
	for (const Aparelho& aparelho : lista)
	{
		if (aparelho->isDisabled() || aparelho->isUnplugged())
			continue;
		Teste teste;
		teste.aparelho = aparelho;
		teste.melhorModo = aparelho->getSelectedInstallState().installMode;
		for (auto opcao : {DeviceAPOInfo::INSTALL_SFX_EFX, DeviceAPOInfo::INSTALL_SFX_MFX, DeviceAPOInfo::INSTALL_LFX_GFX})
			if (opcao != teste.melhorModo)
				teste.restantes.push_back(opcao);
		testes[StringHelper::toLowerCase(aparelho->getDeviceGuid())] = teste;
	}

	int falhas = 0;
	while (!testes.empty())
	{
		wstring tubo = L"EqualizerAPODeviceTest";
		{
			ReceiveThread receptor(tubo);
			RegistryHelper::writeValue(APP_REGPATH, L"DeviceTestPipeName", tubo);
			SCOPE_EXIT(RegistryHelper::deleteValue(APP_REGPATH, L"DeviceTestPipeName");)
			for (auto& par : testes)
			{
				par.second.limpar();
				try
				{
					par.second.aparelho->testAPOInstallation();
				}
				catch (DeviceException e)
				{
					registrar(L"AVISO " + e.getMessage());
				}
			}
			ouvirRespostas(receptor, testes);
		}

		bool mudou = false;
		for (auto it = testes.begin(); it != testes.end();)
		{
			Teste& teste = it->second;
			DeviceAPOInfo::InstallState& estado = teste.aparelho->getSelectedInstallState();
			if (teste.completo())
			{
				registrar(L"OK " + nome(teste.aparelho) + L" " + modo(estado.installMode));
				it = testes.erase(it);
				continue;
			}
			if (teste.nota() > teste.melhorNota)
			{
				teste.melhorNota = teste.nota();
				teste.melhorModo = estado.installMode;
			}
			bool acabou = teste.restantes.empty();
			DeviceAPOInfo::InstallMode proximo = acabou ? teste.melhorModo : teste.restantes.front();
			if (!acabou)
				teste.restantes.erase(teste.restantes.begin());
			if (proximo != estado.installMode)
			{
				estado.installMode = proximo;
				estado.useOriginalAPOPreMix = teste.aparelho->getOriginalAPOPreMix() != L"";
				estado.useOriginalAPOPostMix = teste.aparelho->getOriginalAPOPostMix() != L"";
				teste.aparelho->reinstall();
				mudou = true;
			}
			if (acabou)
			{
				registrar(L"FALHOU " + nome(teste.aparelho));
				falhas++;
				it = testes.erase(it);
				continue;
			}
			++it;
		}
		if (mudou)
			ServiceHelper::restartService(L"AudioSrv");
	}
	return falhas;
}

static int instalar()
{
	DeviceAPOInfo::checkProtectedAudioDG(true);

	vector<Aparelho> lista;
	for (const Aparelho& aparelho : aparelhos())
	{
		if (aparelho->isDisabled())
			continue;
		if (aparelho->isInstalled() && !aparelho->canBeUpgraded() && !aparelho->isEnhancementsDisabled())
			continue;
		DeviceAPOInfo::InstallState& estado = aparelho->getSelectedInstallState();
		estado.useOriginalAPOPreMix = aparelho->getOriginalAPOPreMix() != L"";
		estado.useOriginalAPOPostMix = !aparelho->isInput() && aparelho->getOriginalAPOPostMix() != L"";
		if (aparelho->isInstalled())
			aparelho->reinstall();
		else
			aparelho->install();
		lista.push_back(aparelho);
	}

	registrar(L"Reiniciando o serviço de áudio");
	ServiceHelper::restartService(L"AudioSrv");
	return testarEAjustar(lista) == 0 ? OK : PARCIAL;
}

static int remover()
{
	for (const Aparelho& aparelho : aparelhos())
		if (aparelho->isInstalled())
		{
			aparelho->uninstall();
			registrar(L"REMOVIDO " + nome(aparelho));
		}
	ServiceHelper::restartService(L"AudioSrv");
	return OK;
}

// Uma linha por aparelho: tipo, padrão, instalado, melhorias desligadas, GUID e nome.
static int estado()
{
	for (const Aparelho& aparelho : aparelhos())
		if (!aparelho->isDisabled())
			registrar(wstring(aparelho->isInput() ? L"entrada" : L"saida") + L"\t"
				+ (aparelho->isDefaultDevice() ? L"1" : L"0") + L"\t" + (aparelho->isInstalled() ? L"1" : L"0") + L"\t"
				+ (aparelho->isEnhancementsDisabled() ? L"1" : L"0") + L"\t" + aparelho->getDeviceGuid() + L"\t"
				+ nome(aparelho));
	return OK;
}

int main(int argc, char** argv)
{
	string comando = argc > 1 ? argv[1] : "";
	CoInitializeEx(NULL, COINIT_MULTITHREADED);
	try
	{
		if (comando == "instalar")
			return instalar();
		if (comando == "remover")
			return remover();
		if (comando == "estado")
			return estado();
	}
	catch (RegistryException e)
	{
		registrar(L"ERRO " + e.getMessage());
		return ERRO;
	}
	catch (ServiceException e)
	{
		registrar(L"ERRO " + e.getMessage());
		return ERRO;
	}
	catch (ReceiveException e)
	{
		registrar(L"ERRO " + e.getMessage());
		return ERRO;
	}
	printf("Uso: AutonexoMotor instalar | remover | estado\n");
	return USO;
}
