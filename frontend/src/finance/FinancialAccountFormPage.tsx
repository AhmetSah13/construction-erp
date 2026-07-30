import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Input, Select } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  createFinancialAccount,
  FINANCIAL_ACCOUNT_TYPE_LABELS,
  FINANCIAL_ACCOUNT_TYPES,
  getFinancialAccount,
  updateFinancialAccount,
  type FinancialAccountType,
  type FinancialAccountWriteRequest,
} from './financialAccountsApi';

interface AccountFormValues {
  code: string;
  name: string;
  type: FinancialAccountType;
}

const EMPTY_FORM: AccountFormValues = {
  code: '',
  name: '',
  type: 'Bank',
};

function toRequest(values: AccountFormValues): FinancialAccountWriteRequest {
  return {
    code: values.code.trim(),
    name: values.name.trim(),
    type: values.type,
    currency: 'TRY',
  };
}

export default function FinancialAccountFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['financial-account', id],
    queryFn: () => getFinancialAccount(id!),
    enabled: isEdit,
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<AccountFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      code: existing.data.code,
      name: existing.data.name,
      type: existing.data.type,
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: AccountFormValues) =>
      isEdit
        ? updateFinancialAccount(id, toRequest(values))
        : createFinancialAccount(toRequest(values)),
    onSuccess: async (account) => {
      await queryClient.invalidateQueries({ queryKey: ['financial-accounts'] });
      await queryClient.invalidateQueries({ queryKey: ['financial-account', account.id] });
      navigate(`/financial-accounts/${account.id}`);
    },
    onError: (error: unknown) => {
      setFormError(
        error instanceof ApiError && error.validationErrors !== null
          ? Object.values(error.validationErrors).flat().join(' ')
          : toMessage(error),
      );
    },
  });

  const busy = isSubmitting || save.isPending;

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Hesap yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Hesap yüklenemedi">
        {toMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <Alert tone="danger" title="Düzenleme kapalı">
        Bu hesap arşivlendiği için artık düzenlenemez.
      </Alert>
    );
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Hesabı Düzenle' : 'Yeni Hesap'}
        description={
          isEdit
            ? 'Hesap bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Yeni bir kasa veya banka hesabı oluşturun.'
        }
      />

      <form
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        {formError !== null && (
          <Alert tone="danger" className="mb-4" title="Kayıt başarısız">
            {formError}
          </Alert>
        )}

        <Card className="mb-4">
          <CardHeader
            title="Hesap Bilgileri"
            description="Zorunlu alanlar * ile işaretlenmiştir."
          />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Hesap Kodu *"
              {...register('code', {
                required: 'Hesap kodu zorunludur.',
                maxLength: { value: 50, message: 'Hesap kodu en fazla 50 karakter olabilir.' },
              })}
              error={errors.code?.message}
            />

            <Select label="Hesap Türü *" {...register('type')}>
              {FINANCIAL_ACCOUNT_TYPES.map((value) => (
                <option key={value} value={value}>
                  {FINANCIAL_ACCOUNT_TYPE_LABELS[value]}
                </option>
              ))}
            </Select>

            <Input
              label="Hesap Adı *"
              className="md:col-span-2"
              {...register('name', {
                required: 'Hesap adı zorunludur.',
                maxLength: { value: 200, message: 'Hesap adı en fazla 200 karakter olabilir.' },
              })}
              error={errors.name?.message}
            />

            <Input
              label="Para Birimi"
              value="TRY"
              disabled
              readOnly
              className="md:col-span-2"
              hint="Bu sürümde tüm hesaplar TRY para birimindedir."
            />
          </CardBody>

          <CardFooter className="flex flex-wrap items-center justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={() => navigate('/financial-accounts')}
              disabled={busy}
            >
              İptal
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
